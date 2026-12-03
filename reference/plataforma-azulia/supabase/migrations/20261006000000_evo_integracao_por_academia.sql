-- Integração EVO (W12) — por academia, espelho da integração Pacto.
--
-- ✅ APLICADA em produção (dhpqltasfgcbcmrqokra) em 2026-10-07, via MCP, por pedido
--    explícito do dono — registrada em schema_migrations como `evo_integracao_por_academia`
--    (sem o BEGIN/COMMIT abaixo, porque o MCP já aplica numa transação). As 7 consultas de
--    `docs/auditoria/criterios-seguranca.md` ficaram iguais ao baseline, exceto a 4, que
--    ganhou evo_webhook_tokens e evo_webhook_event_payloads — fechadas de propósito, como as
--    equivalentes da Pacto. Reversão: azulia-integracao-evo/verificacao/migration-azulia/reverter.sql.
--
-- Cada escola é um cliente da Azulia com a SUA conta na EVO (DNS + secret key), o
-- SEU plano de API e a SUA cota. Por isso tudo aqui é por `school_id`, exatamente
-- como `school_pacto_sync`. Quem lê e escreve estas tabelas é a API .NET
-- (`azulia-integracao-evo/`), com service role — não há Edge Function nem pg_cron
-- para a EVO: a conciliação diária e o polling da catraca rodam como workers da API.
--
-- Tabela a tabela:
--   school_pacto_sync            → school_evo_sync
--   pacto_set/get_credential     → evo_set/get_credential
--   pacto_webhook_tokens         → evo_webhook_tokens
--   pacto_webhook_events (+ payloads) → evo_webhook_events (+ payloads)
--   pacto_sync_runs              → evo_sync_runs
--   pacto_student_map            → evo_student_map
--   (novo)                       → evo_reservar_requisicoes — cota da API por escola
--   attendances.source           ganha 'evo_turnstile'
--   register_turnstile_attendance ganha p_source (default mantém a Pacto intacta)
--
-- Critérios de segurança respeitados (AGENTS.md, seção 5):
--   R1 — a secret key vai para o cofre; token de webhook só como sha256.
--   R3 — nenhum INSERT liberado para authenticated; nenhum WITH CHECK (true).
--   R5/R6 — a escrita não tem policy para authenticated: passa pela API com service role.
--   R7 — toda função com search_path fixo e volatilidade explícita.
--   SEG-15 — toda função que toca segredo ou escreve em nome da catraca tem EXECUTE
--   revogado de anon E authenticated explicitamente (revogar só de PUBLIC não basta).

BEGIN;

-- ---------------------------------------------------------------------------
-- 1) Configuração por academia
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.school_evo_sync (
  school_id uuid PRIMARY KEY REFERENCES public.schools(id) ON DELETE CASCADE,

  -- Credencial. Na EVO a autenticação é Basic: usuário = DNS da academia (não é
  -- segredo), senha = secret key (vai para o cofre; aqui só o ponteiro).
  api_base_url   text NOT NULL DEFAULT 'https://evo-integracao-api.w12app.com.br',
  evo_dns        text,
  secret_id      uuid,
  api_key_last4  text,
  api_key_set_at timestamptz,

  -- Unidade (idBranch). Equivale ao `empresa_id` da Pacto: uma credencial de rede
  -- enxerga várias unidades, e sem o filtro a sincronização puxaria alunos de todas.
  -- Nulo = credencial de unidade única.
  evo_branch_id   integer,
  evo_branch_name text,

  -- Resultado do "Testar conexão": só o veredito, nunca o corpo da resposta.
  connection_ok               boolean,
  connection_checked_at       timestamptz,
  connection_students_visible integer,

  -- Plano da API contratado pela academia na EVO. Decide o resto:
  --   plus — 1.000 requisições/mês, 100/dia, SEM webhook → catraca por polling;
  --   pro  — cobrado por requisição, COM webhook.
  api_plan    text NOT NULL DEFAULT 'plus',
  access_mode text NOT NULL DEFAULT 'polling',

  -- Polling da catraca. A janela é hora de parede da academia (time sem fuso),
  -- como `class_schedules.start_time`.
  polling_interval_minutes integer NOT NULL DEFAULT 60,
  polling_window_start     time NOT NULL DEFAULT '06:00',
  polling_window_end       time NOT NULL DEFAULT '22:00',
  -- Marca-d'água: até que hora (parede, sem fuso) as passagens já foram lidas.
  -- `timestamp` sem fuso DE PROPÓSITO — converter desloca a aula em 3 horas.
  last_entries_read_until  timestamp,
  last_polled_at           timestamptz,

  -- Liga/desliga. Tudo nasce desligado: nenhuma automação começa ligada.
  --   turnstile_active       — receber as passagens (webhook OU polling) e gravá-las
  --                            no log. Equivale ao `webhook_active` da Pacto, mas na
  --                            EVO a passagem também pode chegar por polling.
  --   auto_attendance_active — transformar a passagem em presença. Desligado com
  --                            turnstile_active ligado é a FASE DE ESCUTA: tudo é
  --                            gravado, nada é decidido.
  turnstile_active       boolean NOT NULL DEFAULT false,
  reconciliation_active  boolean NOT NULL DEFAULT false,
  auto_attendance_active boolean NOT NULL DEFAULT false,

  -- Trava B.
  paused_at              timestamptz,
  paused_reason          text,
  paused_run_id          uuid,
  deactivation_limit_pct integer NOT NULL DEFAULT 20,

  -- Escopo "natação": grupos de atividade da EVO (ids estáveis no catálogo da
  -- academia). Os nomes ficam guardados para a tela não gastar cota só para
  -- desenhar o que já foi escolhido.
  activity_group_ids   integer[] NOT NULL DEFAULT '{}',
  activity_group_names text[]    NOT NULL DEFAULT '{}',

  -- Filtro de idade — só afeta matrícula NOVA.
  age_filter_active  boolean NOT NULL DEFAULT false,
  age_filter_max_age integer,

  -- Rodadas. A incremental (diária) só enxerga quem MUDOU; quem sumiu da academia
  -- só aparece na varredura completa (semanal), e só ela pode desativar por ausência.
  last_reconciliation_at timestamptz,
  last_full_sweep_at     timestamptz,

  -- Cota da API, contada por nós. O número oficial é `/configuration/api-usage`
  -- (guardado em api_usage_*), mas consultá-lo também gasta requisição.
  api_calls_day         integer NOT NULL DEFAULT 0,
  api_calls_day_date    date,
  api_calls_month       integer NOT NULL DEFAULT 0,
  api_calls_month_start date,
  api_usage_hits        integer,
  api_usage_checked_at  timestamptz,

  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),

  CONSTRAINT school_evo_sync_last4_check
    CHECK (api_key_last4 IS NULL OR api_key_last4 ~ '^[A-Za-z0-9]{4}$'),
  CONSTRAINT school_evo_sync_api_plan_check
    CHECK (api_plan = ANY (ARRAY['plus'::text, 'pro'::text])),
  CONSTRAINT school_evo_sync_access_mode_check
    CHECK (access_mode = ANY (ARRAY['polling'::text, 'webhook'::text])),
  -- Webhook é recurso do plano Pro ("Webhook PRO" no swagger da EVO).
  CONSTRAINT school_evo_sync_webhook_requires_pro_check
    CHECK (access_mode = 'polling' OR api_plan = 'pro'),
  CONSTRAINT school_evo_sync_polling_interval_check
    CHECK (polling_interval_minutes BETWEEN 15 AND 1440),
  CONSTRAINT school_evo_sync_polling_window_check
    CHECK (polling_window_start < polling_window_end),
  CONSTRAINT school_evo_sync_deactivation_limit_check
    CHECK (deactivation_limit_pct BETWEEN 1 AND 100),
  CONSTRAINT school_evo_sync_activity_groups_check
    CHECK (cardinality(activity_group_ids) = cardinality(activity_group_names)),
  CONSTRAINT school_evo_sync_age_filter_check
    CHECK ((age_filter_active = false AND age_filter_max_age IS NULL)
        OR (age_filter_active = true AND age_filter_max_age BETWEEN 0 AND 120))
);

COMMENT ON TABLE public.school_evo_sync IS
  'Integração EVO por academia. Escrita só pela API .NET (service role); leitura por admin Azulia e membros da escola, como school_pacto_sync.';
COMMENT ON COLUMN public.school_evo_sync.secret_id IS
  'Id do segredo em vault.secrets. R1: a secret key da EVO nunca vive em coluna do schema public.';
COMMENT ON COLUMN public.school_evo_sync.deactivation_limit_pct IS
  'Trava B: acima deste percentual de desativações a rodada não aplica nada, pausa a integração e notifica o admin Azulia.';

-- Índice da varredura dos workers: eles procuram exatamente este recorte.
CREATE INDEX IF NOT EXISTS school_evo_sync_reconciliation_idx
  ON public.school_evo_sync (school_id)
  WHERE reconciliation_active AND paused_at IS NULL AND secret_id IS NOT NULL;

CREATE INDEX IF NOT EXISTS school_evo_sync_polling_idx
  ON public.school_evo_sync (school_id)
  WHERE turnstile_active AND access_mode = 'polling' AND secret_id IS NOT NULL;

ALTER TABLE public.school_evo_sync ENABLE ROW LEVEL SECURITY;

-- A tela de chamada (professor/coordenador) lê `auto_attendance_active` para
-- decidir se mostra a faixa de aviso — mesma regra de school_pacto_sync.
DROP POLICY IF EXISTS school_evo_sync_select_admin_or_member ON public.school_evo_sync;
CREATE POLICY school_evo_sync_select_admin_or_member
  ON public.school_evo_sync
  FOR SELECT TO authenticated
  USING (
    is_azulia_admin()
    OR school_id = ANY (get_my_school_ids())
  );

REVOKE ALL ON public.school_evo_sync FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.school_evo_sync FROM authenticated;
GRANT SELECT ON public.school_evo_sync TO authenticated;
GRANT ALL ON public.school_evo_sync TO service_role;

-- ---------------------------------------------------------------------------
-- 2) Token do webhook — um por academia, só o hash
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.evo_webhook_tokens (
  id           uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id    uuid NOT NULL REFERENCES public.schools(id) ON DELETE CASCADE,
  token_sha256 text NOT NULL UNIQUE,
  token_prefix text NOT NULL,
  created_at   timestamptz NOT NULL DEFAULT now(),
  created_by   uuid,
  revoked_at   timestamptz,
  -- rotação: o anterior vale por mais 48 h, tempo de recadastrar na EVO
  grace_until  timestamptz,
  -- id do webhook registrado na EVO com este token (para removê-lo ao revogar)
  evo_webhook_id integer
);

CREATE INDEX IF NOT EXISTS evo_webhook_tokens_school_idx
  ON public.evo_webhook_tokens (school_id, created_at DESC);

ALTER TABLE public.evo_webhook_tokens ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.evo_webhook_tokens FROM anon, authenticated;
GRANT ALL ON public.evo_webhook_tokens TO service_role;

-- ---------------------------------------------------------------------------
-- 3) Eventos da catraca/webhook — campos selecionados numa tabela, PII noutra
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.evo_webhook_events (
  id             uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id      uuid NOT NULL REFERENCES public.schools(id) ON DELETE CASCADE,
  received_at    timestamptz NOT NULL DEFAULT now(),
  -- webhook: a EVO chamou; polling: nós perguntamos (`/api/v1/entries`)
  origin         text NOT NULL,
  event_type     text NOT NULL,
  -- idMember na EVO, como texto para casar com students.external_id
  external_id    text,
  student_name   text,
  student_id     uuid REFERENCES public.students(id) ON DELETE SET NULL,
  status         text NOT NULL,
  detail         text,
  token_id       uuid REFERENCES public.evo_webhook_tokens(id) ON DELETE SET NULL,
  -- Chave da passagem (membro + data/hora de parede + catraca). O polling relê
  -- janelas que se sobrepõem; sem isto a mesma passagem entraria duas vezes.
  entry_key      text,
  reprocessed_at timestamptz,

  CONSTRAINT evo_webhook_events_origin_check
    CHECK (origin = ANY (ARRAY['webhook'::text, 'polling'::text])),
  CONSTRAINT evo_webhook_events_status_check
    CHECK (status = ANY (ARRAY['processed'::text, 'duplicate'::text, 'ignored'::text, 'error'::text]))
);

CREATE INDEX IF NOT EXISTS evo_webhook_events_school_recent_idx
  ON public.evo_webhook_events (school_id, received_at DESC);

-- Constraint (e não índice parcial) porque a API grava com
-- `on_conflict=school_id,entry_key` + `ignore-duplicates`, e o ON CONFLICT do
-- PostgREST não alcança índice parcial. NULL não colide com NULL, então eventos
-- sem chave (webhook de outro tipo) continuam entrando quantos forem.
ALTER TABLE public.evo_webhook_events
  DROP CONSTRAINT IF EXISTS evo_webhook_events_school_entry_key_key;
ALTER TABLE public.evo_webhook_events
  ADD CONSTRAINT evo_webhook_events_school_entry_key_key UNIQUE (school_id, entry_key);

ALTER TABLE public.evo_webhook_events ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS evo_webhook_events_select_admin ON public.evo_webhook_events;
CREATE POLICY evo_webhook_events_select_admin
  ON public.evo_webhook_events
  FOR SELECT TO authenticated
  USING (is_azulia_admin());

REVOKE ALL ON public.evo_webhook_events FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.evo_webhook_events FROM authenticated;
GRANT SELECT ON public.evo_webhook_events TO authenticated;
GRANT ALL ON public.evo_webhook_events TO service_role;

-- Corpo bruto: PII e possivelmente cabeçalhos de autenticação. Fechado.
CREATE TABLE IF NOT EXISTS public.evo_webhook_event_payloads (
  event_id uuid PRIMARY KEY REFERENCES public.evo_webhook_events(id) ON DELETE CASCADE,
  payload  jsonb NOT NULL,
  headers  jsonb
);

ALTER TABLE public.evo_webhook_event_payloads ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.evo_webhook_event_payloads FROM anon, authenticated;
GRANT ALL ON public.evo_webhook_event_payloads TO service_role;

-- ---------------------------------------------------------------------------
-- 4) Rodadas de sincronização
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.evo_sync_runs (
  id          uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id   uuid NOT NULL REFERENCES public.schools(id) ON DELETE CASCADE,
  kind        text NOT NULL,
  status      text NOT NULL,
  started_at  timestamptz NOT NULL DEFAULT now(),
  finished_at timestamptz,
  listed_count      integer NOT NULL DEFAULT 0,
  created_count     integer NOT NULL DEFAULT 0,
  deactivated_count integer NOT NULL DEFAULT 0,
  unchanged_count   integer NOT NULL DEFAULT 0,
  ignored_count     integer NOT NULL DEFAULT 0,
  applied     boolean NOT NULL DEFAULT false,
  plan        jsonb,
  message     text,
  -- requisições à EVO gastas nesta rodada
  api_calls   integer NOT NULL DEFAULT 0,
  created_by  uuid,

  CONSTRAINT evo_sync_runs_kind_check
    -- reconciliation = incremental diária; full_sweep = completa semanal (a única
    -- que desativa por ausência); preview = carga inicial simulada.
    CHECK (kind = ANY (ARRAY['preview'::text, 'initial_load'::text, 'reconciliation'::text,
                             'full_sweep'::text, 'manual'::text])),
  CONSTRAINT evo_sync_runs_status_check
    CHECK (status = ANY (ARRAY['running'::text, 'ok'::text, 'partial'::text, 'paused'::text, 'error'::text]))
);

CREATE INDEX IF NOT EXISTS evo_sync_runs_school_recent_idx
  ON public.evo_sync_runs (school_id, started_at DESC);

ALTER TABLE public.evo_sync_runs ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS evo_sync_runs_select_admin ON public.evo_sync_runs;
CREATE POLICY evo_sync_runs_select_admin
  ON public.evo_sync_runs
  FOR SELECT TO authenticated
  USING (is_azulia_admin());

REVOKE ALL ON public.evo_sync_runs FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.evo_sync_runs FROM authenticated;
GRANT SELECT ON public.evo_sync_runs TO authenticated;
GRANT ALL ON public.evo_sync_runs TO service_role;

ALTER TABLE public.school_evo_sync
  DROP CONSTRAINT IF EXISTS school_evo_sync_paused_run_fk;
ALTER TABLE public.school_evo_sync
  ADD CONSTRAINT school_evo_sync_paused_run_fk
  FOREIGN KEY (paused_run_id) REFERENCES public.evo_sync_runs(id) ON DELETE SET NULL;

-- ---------------------------------------------------------------------------
-- 5) Mapa de identidade — pela PESSOA (idMember), nunca pelo contrato
-- ---------------------------------------------------------------------------
-- `idMemberMembership` é o contrato e muda na renovação. Casar por ele faz uma
-- renovação criar um duplicado E desativar o original na mesma rodada (FUNC-33).
CREATE TABLE IF NOT EXISTS public.evo_student_map (
  id                       uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id                uuid NOT NULL REFERENCES public.schools(id) ON DELETE CASCADE,
  evo_id_member            bigint NOT NULL,
  azulia_student_id        uuid NOT NULL REFERENCES public.students(id) ON DELETE CASCADE,
  -- último contrato visto, só informativo
  evo_id_member_membership bigint,
  synced_at                timestamptz NOT NULL DEFAULT now(),

  CONSTRAINT evo_student_map_school_member_key  UNIQUE (school_id, evo_id_member),
  CONSTRAINT evo_student_map_school_student_key UNIQUE (school_id, azulia_student_id)
);

ALTER TABLE public.evo_student_map ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS evo_student_map_select_admin_or_member ON public.evo_student_map;
CREATE POLICY evo_student_map_select_admin_or_member
  ON public.evo_student_map
  FOR SELECT TO authenticated
  USING (
    is_azulia_admin()
    OR school_id = ANY (get_my_school_ids())
  );

REVOKE ALL ON public.evo_student_map FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.evo_student_map FROM authenticated;
GRANT SELECT ON public.evo_student_map TO authenticated;
GRANT ALL ON public.evo_student_map TO service_role;

-- ---------------------------------------------------------------------------
-- 6) Cofre
-- ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.evo_set_credential(
  p_school_id   uuid,
  p_dns         text,
  p_branch_id   integer,
  p_branch_name text,
  p_secret      text
)
RETURNS void
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = public
AS $fn$
DECLARE
  v_existing  uuid;
  v_secret_id uuid;
  v_alnum     text;
BEGIN
  IF p_dns IS NULL OR length(btrim(p_dns)) = 0 THEN
    RAISE EXCEPTION 'DNS da academia na EVO é obrigatório';
  END IF;
  IF p_secret IS NULL OR length(btrim(p_secret)) < 8 THEN
    RAISE EXCEPTION 'secret key da EVO muito curta';
  END IF;

  SELECT secret_id INTO v_existing
  FROM public.school_evo_sync
  WHERE school_id = p_school_id;

  IF v_existing IS NULL THEN
    v_secret_id := vault.create_secret(
      btrim(p_secret),
      'evo_secret_key_' || p_school_id::text,
      'Secret key da API EVO da academia ' || p_school_id::text
    );
  ELSE
    PERFORM vault.update_secret(v_existing, btrim(p_secret));
    v_secret_id := v_existing;
  END IF;

  -- O formato da secret key da EVO não é documentado. Os 4 últimos caracteres
  -- ALFANUMÉRICOS bastam para reconhecer a chave e não estouram o CHECK.
  v_alnum := regexp_replace(btrim(p_secret), '[^A-Za-z0-9]', '', 'g');

  INSERT INTO public.school_evo_sync AS s
    (school_id, evo_dns, evo_branch_id, evo_branch_name, secret_id, api_key_last4, api_key_set_at)
  VALUES
    (p_school_id, btrim(p_dns), p_branch_id, p_branch_name, v_secret_id,
     CASE WHEN length(v_alnum) >= 4 THEN right(v_alnum, 4) END, now())
  ON CONFLICT (school_id) DO UPDATE SET
    evo_dns         = EXCLUDED.evo_dns,
    evo_branch_id   = EXCLUDED.evo_branch_id,
    evo_branch_name = EXCLUDED.evo_branch_name,
    secret_id       = EXCLUDED.secret_id,
    api_key_last4   = EXCLUDED.api_key_last4,
    api_key_set_at  = EXCLUDED.api_key_set_at,
    connection_ok   = NULL,
    connection_checked_at = NULL,
    connection_students_visible = NULL,
    updated_at      = now();
END;
$fn$;

REVOKE EXECUTE ON FUNCTION public.evo_set_credential(uuid, text, integer, text, text) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION public.evo_set_credential(uuid, text, integer, text, text) FROM anon, authenticated;
GRANT EXECUTE ON FUNCTION public.evo_set_credential(uuid, text, integer, text, text) TO service_role;

CREATE OR REPLACE FUNCTION public.evo_get_credential(p_school_id uuid)
RETURNS text
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = public
AS $fn$
  SELECT v.decrypted_secret
  FROM public.school_evo_sync s
  JOIN vault.decrypted_secrets v ON v.id = s.secret_id
  WHERE s.school_id = p_school_id;
$fn$;

REVOKE EXECUTE ON FUNCTION public.evo_get_credential(uuid) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION public.evo_get_credential(uuid) FROM anon, authenticated;
GRANT EXECUTE ON FUNCTION public.evo_get_credential(uuid) TO service_role;

-- ---------------------------------------------------------------------------
-- 7) Cota da API por escola
-- ---------------------------------------------------------------------------
-- Reserva N requisições antes de gastá-las. Atômica (trava a linha da escola):
-- dois workers não estouram a cota juntos. Os contadores viram no dia/mês de
-- São Paulo, que é como a EVO conta.
--
-- `p_limite_dia`/`p_limite_mes` vêm da API, que conhece o plano e a reserva que
-- deixa para o que é essencial. Nulo = sem limite (plano Pro).
CREATE OR REPLACE FUNCTION public.evo_reservar_requisicoes(
  p_school_id  uuid,
  p_quantidade integer,
  p_limite_dia integer,
  p_limite_mes integer
)
RETURNS jsonb
LANGUAGE plpgsql
VOLATILE
SECURITY INVOKER
SET search_path = public, pg_temp
AS $fn$
DECLARE
  v_hoje date := (now() AT TIME ZONE 'America/Sao_Paulo')::date;
  v_mes  date := date_trunc('month', (now() AT TIME ZONE 'America/Sao_Paulo'))::date;
  v_dia_atual int;
  v_mes_atual int;
BEGIN
  IF p_quantidade IS NULL OR p_quantidade < 1 THEN
    RAISE EXCEPTION 'quantidade inválida';
  END IF;

  SELECT CASE WHEN api_calls_day_date = v_hoje THEN api_calls_day ELSE 0 END,
         CASE WHEN api_calls_month_start = v_mes THEN api_calls_month ELSE 0 END
    INTO v_dia_atual, v_mes_atual
    FROM public.school_evo_sync
   WHERE school_id = p_school_id
   FOR UPDATE;

  IF NOT FOUND THEN
    RETURN jsonb_build_object('ok', false, 'motivo', 'escola sem integração EVO');
  END IF;

  IF p_limite_dia IS NOT NULL AND v_dia_atual + p_quantidade > p_limite_dia THEN
    RETURN jsonb_build_object('ok', false, 'motivo', 'cota_dia', 'dia', v_dia_atual, 'mes', v_mes_atual);
  END IF;
  IF p_limite_mes IS NOT NULL AND v_mes_atual + p_quantidade > p_limite_mes THEN
    RETURN jsonb_build_object('ok', false, 'motivo', 'cota_mes', 'dia', v_dia_atual, 'mes', v_mes_atual);
  END IF;

  UPDATE public.school_evo_sync
     SET api_calls_day         = v_dia_atual + p_quantidade,
         api_calls_day_date    = v_hoje,
         api_calls_month       = v_mes_atual + p_quantidade,
         api_calls_month_start = v_mes
   WHERE school_id = p_school_id;

  RETURN jsonb_build_object('ok', true,
    'dia', v_dia_atual + p_quantidade, 'mes', v_mes_atual + p_quantidade);
END;
$fn$;

REVOKE EXECUTE ON FUNCTION public.evo_reservar_requisicoes(uuid, integer, integer, integer) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION public.evo_reservar_requisicoes(uuid, integer, integer, integer) FROM anon, authenticated;
GRANT EXECUTE ON FUNCTION public.evo_reservar_requisicoes(uuid, integer, integer, integer) TO service_role;

-- ---------------------------------------------------------------------------
-- 8) Presença pela catraca da EVO
-- ---------------------------------------------------------------------------
ALTER TABLE public.attendances
  DROP CONSTRAINT IF EXISTS attendances_source_check;
ALTER TABLE public.attendances
  ADD CONSTRAINT attendances_source_check
  CHECK (source = ANY (ARRAY['manual'::text, 'pacto_turnstile'::text, 'evo_turnstile'::text]));

COMMENT ON COLUMN public.attendances.source IS
  'Quem criou a linha: ''manual'' (alguém na tela), ''pacto_turnstile'' ou ''evo_turnstile'' (catraca). '
  'Não muda quando um humano corrige o status depois.';

-- A RPC ganha `p_source`. Mudar a lista de parâmetros muda a identidade da
-- função, então é DROP + CREATE — dentro desta transação, de modo que o
-- `pacto-webhook` nunca a encontra ausente. O default 'pacto_turnstile' mantém
-- a chamada da Pacto (que não passa p_source) funcionando sem republicar nada.
-- O corpo é o mesmo de 20260927000000_presenca_automatica_catraca.sql; só a
-- origem gravada mudou de constante para parâmetro validado.
DROP FUNCTION IF EXISTS public.register_turnstile_attendance(uuid, uuid, date, time, jsonb);

CREATE OR REPLACE FUNCTION public.register_turnstile_attendance(
  p_school_id    uuid,
  p_student_id   uuid,
  p_entrada_date date,
  p_entrada_time time,
  p_detail       jsonb DEFAULT '{}'::jsonb,
  p_source       text  DEFAULT 'pacto_turnstile'
)
RETURNS jsonb
LANGUAGE plpgsql
VOLATILE
SECURITY INVOKER
SET search_path = public, pg_temp
AS $$
DECLARE
  v_entrada    timestamp := p_entrada_date + p_entrada_time;
  v_isodow     int       := EXTRACT(isodow FROM p_entrada_date)::int;
  v_slot       record;
  v_session_id uuid;
  v_inserida   int;
BEGIN
  -- Allowlist: só origens de catraca. 'manual' por aqui seria mentir a origem.
  IF p_source IS NULL OR p_source NOT IN ('pacto_turnstile', 'evo_turnstile') THEN
    RAISE EXCEPTION 'origem de catraca inválida: %', p_source;
  END IF;

  IF NOT EXISTS (
    SELECT 1
      FROM enrollments e
      JOIN class_groups g ON g.id = e.class_group_id
     WHERE e.student_id = p_student_id
       AND e.status = 'active'
       AND g.school_id = p_school_id
       AND g.is_active
       AND NOT g.is_holding_class
  ) THEN
    RETURN jsonb_build_object('situacao', 'sem_turma');
  END IF;

  IF NOT EXISTS (
    SELECT 1
      FROM enrollments e
      JOIN class_groups g    ON g.id = e.class_group_id
      JOIN class_schedules s ON s.class_group_id = g.id
     WHERE e.student_id = p_student_id
       AND e.status = 'active'
       AND g.school_id = p_school_id
       AND g.is_active
       AND NOT g.is_holding_class
       AND s.weekday = v_isodow
  ) THEN
    RETURN jsonb_build_object('situacao', 'turma_sem_aula');
  END IF;

  -- A soma `data + time` evita `time '00:15' - interval '30 min'` dar a volta
  -- para 23:45 e nunca casar.
  SELECT g.id AS class_group_id, g.name AS turma, s.start_time
    INTO v_slot
    FROM enrollments e
    JOIN class_groups g    ON g.id = e.class_group_id
    JOIN class_schedules s ON s.class_group_id = g.id
   WHERE e.student_id = p_student_id
     AND e.status = 'active'
     AND g.school_id = p_school_id
     AND g.is_active
     AND NOT g.is_holding_class
     AND s.weekday = v_isodow
     AND v_entrada >= (p_entrada_date + s.start_time) - interval '30 minutes'
     AND v_entrada <= (p_entrada_date + s.end_time)
   ORDER BY abs(EXTRACT(epoch FROM (v_entrada - (p_entrada_date + s.start_time)))) ASC,
            s.start_time ASC
   LIMIT 1;

  IF NOT FOUND THEN
    RETURN jsonb_build_object('situacao', 'fora_da_janela');
  END IF;

  INSERT INTO class_sessions (class_group_id, session_date, start_time, status)
  VALUES (v_slot.class_group_id, p_entrada_date, v_slot.start_time, 'in_progress')
  ON CONFLICT (class_group_id, session_date, start_time) DO NOTHING;

  SELECT id INTO v_session_id
    FROM class_sessions
   WHERE class_group_id = v_slot.class_group_id
     AND session_date = p_entrada_date
     AND start_time = v_slot.start_time;

  -- `marked_at` fica no DEFAULT. A hora da catraca vai em source_detail->>'hora'.
  INSERT INTO attendances (class_session_id, student_id, status, source, source_detail)
  VALUES (v_session_id, p_student_id, 'present', p_source, p_detail)
  ON CONFLICT (class_session_id, student_id) DO NOTHING;

  GET DIAGNOSTICS v_inserida = ROW_COUNT;

  RETURN jsonb_build_object(
    'situacao',       CASE WHEN v_inserida > 0 THEN 'registrada' ELSE 'ja_marcado' END,
    'session_id',     v_session_id,
    'class_group_id', v_slot.class_group_id,
    'turma',          v_slot.turma,
    'inicio',         to_char(v_slot.start_time, 'HH24:MI')
  );
END;
$$;

REVOKE ALL ON FUNCTION public.register_turnstile_attendance(uuid, uuid, date, time, jsonb, text)
  FROM PUBLIC, anon, authenticated;
GRANT EXECUTE ON FUNCTION public.register_turnstile_attendance(uuid, uuid, date, time, jsonb, text)
  TO service_role;

COMMIT;
