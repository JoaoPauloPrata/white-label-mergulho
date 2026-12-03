-- Integração Tecnofit — por academia, espelho da integração EVO.
--
-- APLICADA em 2026-11-04 via MCP (no banco: versão 20261105024712, nome
--    tecnofit_integracao_por_academia), sem o BEGIN/COMMIT. Escrita em 2026-11-02 só a partir da documentação pública da API
--    externa da Tecnofit (https://api-externa-tecnofit.readme.io), sem conta de
--    teste. Aplicar em produção é pedido explícito do dono, item a item
--    (AGENTS.md, seção 2). Depende de 20261006000000_evo_integracao_por_academia.sql
--    (a RPC da catraca com p_source), que já está aplicada.
--    Validação: azulia-integracao-evo/verificacao/migration-tecnofit/rodar.sh (Docker).
--    Reversão:  azulia-integracao-evo/verificacao/migration-tecnofit/reverter.sql.
--
-- Cada escola é um cliente da Azulia com a SUA chave na Tecnofit (API_KEY +
-- API_SECRET, geradas em Gerencial → API ABERTA). Tudo é por `school_id`, como
-- `school_evo_sync`. Quem lê e escreve estas tabelas é a mesma API .NET da EVO
-- (`azulia-integracao-evo/`), com service role — a conciliação diária e a leitura
-- da catraca rodam como workers dela.
--
-- Tabela a tabela, em relação à EVO:
--   school_evo_sync                → school_tecnofit_sync  (sem plano de API nem cota:
--                                    a Tecnofit limita por minuto, não por mês)
--   evo_set/get_credential         → tecnofit_set/get_credential (o par vai junto ao cofre)
--   evo_webhook_events (+payloads) → tecnofit_turnstile_events (+payloads)
--   evo_webhook_tokens             → (nenhum: a catraca é lida por polling; o webhook da
--                                    Tecnofit ainda não tem evento de catraca documentado)
--   evo_sync_runs                  → tecnofit_sync_runs
--   evo_student_map                → tecnofit_student_map
--   evo_reservar_requisicoes       → (nenhum)
--   attendances.source             ganha 'tecnofit_turnstile'
--   register_turnstile_attendance  aceita 'tecnofit_turnstile' (mesma assinatura)
--
-- `schools.integration_vendor` já aceita 'tecnofit' desde 20260818000000.
--
-- Critérios de segurança respeitados (AGENTS.md, seção 5):
--   R1 — chave e segredo vão para o cofre; o schema public guarda só o ponteiro e os
--        4 últimos caracteres da API_KEY.
--   R3 — nenhum INSERT liberado para authenticated; nenhum WITH CHECK (true).
--   R5/R6 — a escrita não tem policy para authenticated: passa pela API com service role.
--   R7 — toda função com search_path fixo e volatilidade explícita.
--   SEG-15 — toda função que toca segredo ou escreve em nome da catraca tem EXECUTE
--   revogado de anon E authenticated explicitamente.

BEGIN;

-- ---------------------------------------------------------------------------
-- 1) Configuração por academia
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.school_tecnofit_sync (
  school_id uuid PRIMARY KEY REFERENCES public.schools(id) ON DELETE CASCADE,

  -- Credencial. Login com API_KEY + API_SECRET devolve um Bearer com validade. A
  -- própria Tecnofit pede sigilo das duas, então as duas vão para o cofre, juntas.
  api_base_url   text NOT NULL DEFAULT 'https://integracao.tecnofit.com.br',
  secret_id      uuid,
  api_key_last4  text,
  api_key_set_at timestamptz,

  -- Unidade (cabeçalho X-Company-Id). Só a chave "Integração Multiempresa" enxerga
  -- mais de uma; sem o filtro a sincronização puxaria alunos da rede inteira.
  -- Nulo = chave de unidade avulsa.
  tecnofit_company_id   bigint,
  tecnofit_company_name text,

  -- Resultado do "Testar conexão": só o veredito, nunca o corpo da resposta.
  connection_ok               boolean,
  connection_checked_at       timestamptz,
  connection_students_visible integer,

  -- Leitura da catraca (GET /v1/attendances?type=turnstile). A janela é hora de
  -- parede da academia (time sem fuso), como `class_schedules.start_time`.
  polling_interval_minutes integer NOT NULL DEFAULT 15,
  polling_window_start     time NOT NULL DEFAULT '06:00',
  polling_window_end       time NOT NULL DEFAULT '22:00',
  -- Marca-d'água: até que hora (parede, sem fuso) as passagens já foram lidas.
  -- `timestamp` sem fuso DE PROPÓSITO — converter desloca a aula em 3 horas.
  last_attendances_read_until timestamp,
  last_polled_at              timestamptz,

  -- Liga/desliga. Tudo nasce desligado.
  --   turnstile_active       — ler as passagens e gravá-las no log;
  --   auto_attendance_active — transformar a passagem em presença. Desligado com
  --                            turnstile_active ligado é a FASE DE ESCUTA.
  turnstile_active       boolean NOT NULL DEFAULT false,
  reconciliation_active  boolean NOT NULL DEFAULT false,
  auto_attendance_active boolean NOT NULL DEFAULT false,

  -- Trava B.
  paused_at              timestamptz,
  paused_reason          text,
  paused_run_id          uuid,
  deactivation_limit_pct integer NOT NULL DEFAULT 20,

  -- Escopo "natação": modalidades da Tecnofit (GET /v1/modalities). Os nomes ficam
  -- guardados para a tela não precisar chamar a Tecnofit só para desenhar a escolha.
  modality_ids   bigint[] NOT NULL DEFAULT '{}',
  modality_names text[]   NOT NULL DEFAULT '{}',

  -- Filtro de idade — só afeta matrícula NOVA.
  age_filter_active  boolean NOT NULL DEFAULT false,
  age_filter_max_age integer,

  -- Rodadas. Na Tecnofit toda rodada é completa (não há "alterados desde").
  last_reconciliation_at timestamptz,
  last_full_sweep_at     timestamptz,

  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),

  CONSTRAINT school_tecnofit_sync_last4_check
    CHECK (api_key_last4 IS NULL OR api_key_last4 ~ '^[A-Za-z0-9]{4}$'),
  -- Sem cota mensal, o piso só evita martelar a API (limite por IP, dividido entre
  -- todas as escolas).
  CONSTRAINT school_tecnofit_sync_polling_interval_check
    CHECK (polling_interval_minutes BETWEEN 5 AND 1440),
  CONSTRAINT school_tecnofit_sync_polling_window_check
    CHECK (polling_window_start < polling_window_end),
  CONSTRAINT school_tecnofit_sync_deactivation_limit_check
    CHECK (deactivation_limit_pct BETWEEN 1 AND 100),
  CONSTRAINT school_tecnofit_sync_modalities_check
    CHECK (cardinality(modality_ids) = cardinality(modality_names)),
  CONSTRAINT school_tecnofit_sync_age_filter_check
    CHECK ((age_filter_active = false AND age_filter_max_age IS NULL)
        OR (age_filter_active = true AND age_filter_max_age BETWEEN 0 AND 120))
  -- Sem CHECK cruzando colunas que a API grava em separado (ex.: "presença
  -- automática exige catraca"): a API grava por upsert parcial do PostgREST, e o
  -- Postgres avalia o CHECK na linha PROPOSTA pelo INSERT — com os defaults nas
  -- colunas ausentes — antes do ON CONFLICT. Um CHECK desses recusaria sempre o
  -- clique. Essa regra vive na API (EndpointsTecnofit.Alternar).
);

COMMENT ON TABLE public.school_tecnofit_sync IS
  'Integração Tecnofit por academia. Escrita só pela API .NET (service role); leitura por admin Azulia e membros da escola, como school_evo_sync.';
COMMENT ON COLUMN public.school_tecnofit_sync.secret_id IS
  'Id do segredo em vault.secrets (JSON com api_key e api_secret). R1: a credencial da Tecnofit nunca vive em coluna do schema public.';
COMMENT ON COLUMN public.school_tecnofit_sync.deactivation_limit_pct IS
  'Trava B: acima deste percentual de desativações a rodada não aplica nada, pausa a integração e notifica o admin Azulia.';

CREATE INDEX IF NOT EXISTS school_tecnofit_sync_reconciliation_idx
  ON public.school_tecnofit_sync (school_id)
  WHERE reconciliation_active AND paused_at IS NULL AND secret_id IS NOT NULL;

CREATE INDEX IF NOT EXISTS school_tecnofit_sync_polling_idx
  ON public.school_tecnofit_sync (school_id)
  WHERE turnstile_active AND secret_id IS NOT NULL;

ALTER TABLE public.school_tecnofit_sync ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS school_tecnofit_sync_select_admin_or_member ON public.school_tecnofit_sync;
CREATE POLICY school_tecnofit_sync_select_admin_or_member
  ON public.school_tecnofit_sync
  FOR SELECT TO authenticated
  USING (
    is_azulia_admin()
    OR school_id = ANY (get_my_school_ids())
  );

REVOKE ALL ON public.school_tecnofit_sync FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.school_tecnofit_sync FROM authenticated;
GRANT SELECT ON public.school_tecnofit_sync TO authenticated;
GRANT ALL ON public.school_tecnofit_sync TO service_role;

-- ---------------------------------------------------------------------------
-- 2) Passagens da catraca — campos selecionados numa tabela, PII noutra
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.tecnofit_turnstile_events (
  id             uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id      uuid NOT NULL REFERENCES public.schools(id) ON DELETE CASCADE,
  received_at    timestamptz NOT NULL DEFAULT now(),
  -- polling: nós perguntamos (/v1/attendances). 'webhook' fica reservado para
  -- quando a Tecnofit documentar o evento da catraca.
  origin         text NOT NULL,
  event_type     text NOT NULL,
  -- id do cliente na Tecnofit, como texto para casar com students.external_id
  external_id    text,
  student_name   text,
  student_id     uuid REFERENCES public.students(id) ON DELETE SET NULL,
  status         text NOT NULL,
  detail         text,
  -- Chave da passagem (cliente + data/hora de parede + tipo). O polling relê
  -- janelas que se sobrepõem; sem isto a mesma passagem entraria duas vezes.
  entry_key      text,
  reprocessed_at timestamptz,

  CONSTRAINT tecnofit_turnstile_events_origin_check
    CHECK (origin = ANY (ARRAY['polling'::text, 'webhook'::text])),
  CONSTRAINT tecnofit_turnstile_events_status_check
    CHECK (status = ANY (ARRAY['processed'::text, 'duplicate'::text, 'ignored'::text, 'error'::text]))
);

CREATE INDEX IF NOT EXISTS tecnofit_turnstile_events_school_recent_idx
  ON public.tecnofit_turnstile_events (school_id, received_at DESC);

-- Constraint (e não índice parcial): a API grava com on_conflict=school_id,entry_key,
-- que o PostgREST não alcança em índice parcial. NULL não colide com NULL.
ALTER TABLE public.tecnofit_turnstile_events
  DROP CONSTRAINT IF EXISTS tecnofit_turnstile_events_school_entry_key_key;
ALTER TABLE public.tecnofit_turnstile_events
  ADD CONSTRAINT tecnofit_turnstile_events_school_entry_key_key UNIQUE (school_id, entry_key);

ALTER TABLE public.tecnofit_turnstile_events ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS tecnofit_turnstile_events_select_admin ON public.tecnofit_turnstile_events;
CREATE POLICY tecnofit_turnstile_events_select_admin
  ON public.tecnofit_turnstile_events
  FOR SELECT TO authenticated
  USING (is_azulia_admin());

REVOKE ALL ON public.tecnofit_turnstile_events FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.tecnofit_turnstile_events FROM authenticated;
GRANT SELECT ON public.tecnofit_turnstile_events TO authenticated;
GRANT ALL ON public.tecnofit_turnstile_events TO service_role;

-- Corpo bruto: PII. Fechado.
CREATE TABLE IF NOT EXISTS public.tecnofit_turnstile_event_payloads (
  event_id uuid PRIMARY KEY REFERENCES public.tecnofit_turnstile_events(id) ON DELETE CASCADE,
  payload  jsonb NOT NULL
);

ALTER TABLE public.tecnofit_turnstile_event_payloads ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.tecnofit_turnstile_event_payloads FROM anon, authenticated;
GRANT ALL ON public.tecnofit_turnstile_event_payloads TO service_role;

-- ---------------------------------------------------------------------------
-- 3) Rodadas de sincronização
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.tecnofit_sync_runs (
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
  -- O plano no formato da prévia. A rodada roda em segundo plano (ler o contrato de
  -- cada aluno leva minutos), e é daqui que a tela lê o resultado.
  plan        jsonb,
  message     text,
  -- requisições à Tecnofit gastas nesta rodada (login incluído)
  api_calls   integer NOT NULL DEFAULT 0,
  created_by  uuid,

  CONSTRAINT tecnofit_sync_runs_kind_check
    CHECK (kind = ANY (ARRAY['preview'::text, 'initial_load'::text, 'full_sweep'::text, 'manual'::text])),
  CONSTRAINT tecnofit_sync_runs_status_check
    CHECK (status = ANY (ARRAY['running'::text, 'ok'::text, 'partial'::text, 'paused'::text, 'error'::text]))
);

CREATE INDEX IF NOT EXISTS tecnofit_sync_runs_school_recent_idx
  ON public.tecnofit_sync_runs (school_id, started_at DESC);

ALTER TABLE public.tecnofit_sync_runs ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS tecnofit_sync_runs_select_admin ON public.tecnofit_sync_runs;
CREATE POLICY tecnofit_sync_runs_select_admin
  ON public.tecnofit_sync_runs
  FOR SELECT TO authenticated
  USING (is_azulia_admin());

REVOKE ALL ON public.tecnofit_sync_runs FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.tecnofit_sync_runs FROM authenticated;
GRANT SELECT ON public.tecnofit_sync_runs TO authenticated;
GRANT ALL ON public.tecnofit_sync_runs TO service_role;

ALTER TABLE public.school_tecnofit_sync
  DROP CONSTRAINT IF EXISTS school_tecnofit_sync_paused_run_fk;
ALTER TABLE public.school_tecnofit_sync
  ADD CONSTRAINT school_tecnofit_sync_paused_run_fk
  FOREIGN KEY (paused_run_id) REFERENCES public.tecnofit_sync_runs(id) ON DELETE SET NULL;

-- ---------------------------------------------------------------------------
-- 4) Mapa de identidade — pela PESSOA (id do cliente), nunca pelo contrato
-- ---------------------------------------------------------------------------
-- O id do contrato do cliente muda na renovação. Casar por ele faz uma renovação
-- criar um duplicado E desativar o original na mesma rodada (FUNC-33).
CREATE TABLE IF NOT EXISTS public.tecnofit_student_map (
  id                            uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id                     uuid NOT NULL REFERENCES public.schools(id) ON DELETE CASCADE,
  tecnofit_customer_id          bigint NOT NULL,
  azulia_student_id             uuid NOT NULL REFERENCES public.students(id) ON DELETE CASCADE,
  -- último contrato visto, só informativo
  tecnofit_customer_contract_id bigint,
  synced_at                     timestamptz NOT NULL DEFAULT now(),

  CONSTRAINT tecnofit_student_map_school_customer_key UNIQUE (school_id, tecnofit_customer_id),
  CONSTRAINT tecnofit_student_map_school_student_key  UNIQUE (school_id, azulia_student_id)
);

ALTER TABLE public.tecnofit_student_map ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS tecnofit_student_map_select_admin_or_member ON public.tecnofit_student_map;
CREATE POLICY tecnofit_student_map_select_admin_or_member
  ON public.tecnofit_student_map
  FOR SELECT TO authenticated
  USING (
    is_azulia_admin()
    OR school_id = ANY (get_my_school_ids())
  );

REVOKE ALL ON public.tecnofit_student_map FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.tecnofit_student_map FROM authenticated;
GRANT SELECT ON public.tecnofit_student_map TO authenticated;
GRANT ALL ON public.tecnofit_student_map TO service_role;

-- ---------------------------------------------------------------------------
-- 5) Cofre — a chave e o segredo num segredo só, como JSON
-- ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.tecnofit_set_credential(
  p_school_id    uuid,
  p_api_key      text,
  p_api_secret   text,
  p_company_id   bigint,
  p_company_name text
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
  v_par       text;
  v_alnum     text;
BEGIN
  IF p_api_key IS NULL OR length(btrim(p_api_key)) < 8 THEN
    RAISE EXCEPTION 'API_KEY da Tecnofit muito curta';
  END IF;
  IF p_api_secret IS NULL OR length(btrim(p_api_secret)) < 8 THEN
    RAISE EXCEPTION 'API_SECRET da Tecnofit muito curta';
  END IF;

  v_par := jsonb_build_object('api_key', btrim(p_api_key), 'api_secret', btrim(p_api_secret))::text;

  SELECT secret_id INTO v_existing
  FROM public.school_tecnofit_sync
  WHERE school_id = p_school_id;

  IF v_existing IS NULL THEN
    v_secret_id := vault.create_secret(
      v_par,
      'tecnofit_api_key_' || p_school_id::text,
      'API_KEY e API_SECRET da Tecnofit da academia ' || p_school_id::text
    );
  ELSE
    PERFORM vault.update_secret(v_existing, v_par);
    v_secret_id := v_existing;
  END IF;

  -- Os 4 últimos caracteres ALFANUMÉRICOS da API_KEY (a pública) bastam para
  -- reconhecer a chave. Nunca do segredo.
  v_alnum := regexp_replace(btrim(p_api_key), '[^A-Za-z0-9]', '', 'g');

  INSERT INTO public.school_tecnofit_sync AS s
    (school_id, tecnofit_company_id, tecnofit_company_name, secret_id, api_key_last4, api_key_set_at)
  VALUES
    (p_school_id, p_company_id, p_company_name, v_secret_id,
     CASE WHEN length(v_alnum) >= 4 THEN right(v_alnum, 4) END, now())
  ON CONFLICT (school_id) DO UPDATE SET
    tecnofit_company_id   = EXCLUDED.tecnofit_company_id,
    tecnofit_company_name = EXCLUDED.tecnofit_company_name,
    secret_id             = EXCLUDED.secret_id,
    api_key_last4         = EXCLUDED.api_key_last4,
    api_key_set_at        = EXCLUDED.api_key_set_at,
    connection_ok         = NULL,
    connection_checked_at = NULL,
    connection_students_visible = NULL,
    updated_at            = now();
END;
$fn$;

REVOKE EXECUTE ON FUNCTION public.tecnofit_set_credential(uuid, text, text, bigint, text) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION public.tecnofit_set_credential(uuid, text, text, bigint, text) FROM anon, authenticated;
GRANT EXECUTE ON FUNCTION public.tecnofit_set_credential(uuid, text, text, bigint, text) TO service_role;

-- Devolve o JSON {"api_key", "api_secret"} como texto. Só a API .NET chama.
CREATE OR REPLACE FUNCTION public.tecnofit_get_credential(p_school_id uuid)
RETURNS text
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = public
AS $fn$
  SELECT v.decrypted_secret
  FROM public.school_tecnofit_sync s
  JOIN vault.decrypted_secrets v ON v.id = s.secret_id
  WHERE s.school_id = p_school_id;
$fn$;

REVOKE EXECUTE ON FUNCTION public.tecnofit_get_credential(uuid) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION public.tecnofit_get_credential(uuid) FROM anon, authenticated;
GRANT EXECUTE ON FUNCTION public.tecnofit_get_credential(uuid) TO service_role;

-- ---------------------------------------------------------------------------
-- 6) Presença pela catraca da Tecnofit
-- ---------------------------------------------------------------------------
ALTER TABLE public.attendances
  DROP CONSTRAINT IF EXISTS attendances_source_check;
ALTER TABLE public.attendances
  ADD CONSTRAINT attendances_source_check
  CHECK (source = ANY (ARRAY['manual'::text, 'pacto_turnstile'::text, 'evo_turnstile'::text,
                             'tecnofit_turnstile'::text]));

COMMENT ON COLUMN public.attendances.source IS
  'Quem criou a linha: ''manual'' (alguém na tela), ''pacto_turnstile'', ''evo_turnstile'' ou '
  '''tecnofit_turnstile'' (catraca). Não muda quando um humano corrige o status depois.';

-- Mesma assinatura da 20261006000000 (CREATE OR REPLACE, sem DROP): só a allowlist
-- de origens ganha 'tecnofit_turnstile'. O corpo é idêntico ao de lá; o default
-- 'pacto_turnstile' continua mantendo o pacto-webhook intacto.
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
  IF p_source IS NULL OR p_source NOT IN ('pacto_turnstile', 'evo_turnstile', 'tecnofit_turnstile') THEN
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
