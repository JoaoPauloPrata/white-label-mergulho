-- Integração Pacto — fundação: o gate deixa de ser global e passa a ser por academia.
--
-- ⚠️ ESTA MIGRATION AINDA NÃO FOI APLICADA em produção (dhpqltasfgcbcmrqokra).
--    O workspace de auditoria é somente-leitura; aplicar depende de pedido explícito
--    do dono. Confira `supabase_migrations.schema_migrations` antes (AGENTS.md, seção 1)
--    e aplique pelo SQL Editor ou MCP — não por `db push`.
--
-- Origem: analise/02-funcionamento/relatorio-integracao-pacto.html (cenas 01 a 10).
--
-- O que muda, um parágrafo por bloco:
--   1. `schools.integration_vendor` — a coluna que substitui a constante
--      PACTO_INTEGRATION_ENABLED do front. Uma academia fala com um sistema por vez.
--   2. A credencial da Pacto passa a ser por academia, guardada no cofre
--      (`vault.secrets`). O banco de aplicação fica só com o id do segredo e os quatro
--      últimos dígitos. Isso encerra SEG-14 (chave única para toda a plataforma).
--   3. O webhook ganha token por academia — guardamos apenas o sha256, com janela de
--      graça de 48 h para a rotação.
--   4. O evento recebido é registrado em duas tabelas: campos selecionados numa, corpo
--      bruto (PII) noutra, fechada ao `service_role`.
--   5. A rodada de sincronização vira dado de apuração (`pacto_sync_runs`), e a pausa
--      automática (trava B) vira estado explícito da academia.
--
-- Critérios de segurança respeitados (AGENTS.md, seção 5):
--   R1 — nenhum segredo em coluna legível por anon/authenticated: o segredo vai para o
--        cofre e a chave do webhook só existe como hash.
--   R3 — todo INSERT amarrado ao tenant; nenhum WITH CHECK (true).
--   R5/R6 — a fronteira vive no RLS. A escrita da credencial não tem policy para
--        `authenticated` de propósito: passa por server function com service role.
--   R7 — função nova com search_path fixo e volatilidade explícita.

BEGIN;

-- ---------------------------------------------------------------------------
-- 1) O gate por academia
-- ---------------------------------------------------------------------------
-- `none` é o padrão: a academia cadastra alunos direto na Azulia. Só `pacto` tem
-- conector escrito; os demais existem na coluna desde já para que a tela de escolha
-- (cena 01) não precise ser redesenhada quando o segundo conector chegar.
ALTER TABLE public.schools
  ADD COLUMN IF NOT EXISTS integration_vendor text NOT NULL DEFAULT 'none';

ALTER TABLE public.schools
  DROP CONSTRAINT IF EXISTS schools_integration_vendor_check;

ALTER TABLE public.schools
  ADD CONSTRAINT schools_integration_vendor_check
  CHECK (integration_vendor = ANY (ARRAY[
    'none'::text, 'pacto'::text, 'sagas'::text, 'evo'::text,
    'tecnofit'::text, 'nextfit'::text
  ]));

COMMENT ON COLUMN public.schools.integration_vendor IS
  'Sistema de gestão com que esta academia conversa. Substitui a constante global PACTO_INTEGRATION_ENABLED. Escrita só por azulia_admin (policy schools_admin_all).';

-- Nada de policy nova aqui, de propósito: a escrita em `schools` já é exclusiva de
-- azulia_admin (`schools_admin_all`, FOR ALL com is_azulia_admin()) e a leitura por
-- membro da escola já vem de `schools_select`.

-- ---------------------------------------------------------------------------
-- 2) Credencial por academia — encerra SEG-14
-- ---------------------------------------------------------------------------
ALTER TABLE public.school_pacto_sync
  ADD COLUMN IF NOT EXISTS api_base_url text NOT NULL DEFAULT 'https://apigw.pactosolucoes.com.br',
  -- id em vault.secrets; a chave em si nunca fica no schema public
  ADD COLUMN IF NOT EXISTS secret_id uuid,
  ADD COLUMN IF NOT EXISTS api_key_last4 text,
  ADD COLUMN IF NOT EXISTS api_key_set_at timestamptz,
  -- resultado do "Testar conexão" (cena 03): só o veredito, nunca o corpo da resposta
  ADD COLUMN IF NOT EXISTS connection_ok boolean,
  ADD COLUMN IF NOT EXISTS connection_checked_at timestamptz,
  ADD COLUMN IF NOT EXISTS connection_students_visible integer,
  -- webhook e reconciliação, ligáveis um sem o outro
  ADD COLUMN IF NOT EXISTS webhook_active boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS reconciliation_active boolean NOT NULL DEFAULT false,
  -- trava B: pausa automática por volume anômalo (cena 07)
  ADD COLUMN IF NOT EXISTS paused_at timestamptz,
  ADD COLUMN IF NOT EXISTS paused_reason text,
  ADD COLUMN IF NOT EXISTS paused_run_id uuid,
  -- limite da trava B: percentual de alunos ativos que uma rodada pode desativar
  ADD COLUMN IF NOT EXISTS deactivation_limit_pct integer NOT NULL DEFAULT 20;

ALTER TABLE public.school_pacto_sync
  DROP CONSTRAINT IF EXISTS school_pacto_sync_last4_check;
ALTER TABLE public.school_pacto_sync
  ADD CONSTRAINT school_pacto_sync_last4_check
  CHECK (api_key_last4 IS NULL OR api_key_last4 ~ '^[A-Za-z0-9]{4}$');

ALTER TABLE public.school_pacto_sync
  DROP CONSTRAINT IF EXISTS school_pacto_sync_deactivation_limit_check;
ALTER TABLE public.school_pacto_sync
  ADD CONSTRAINT school_pacto_sync_deactivation_limit_check
  CHECK (deactivation_limit_pct BETWEEN 1 AND 100);

-- A turma de espera pode não existir quando a credencial é cadastrada — o admin
-- preenche a credencial antes de a academia ter turma alguma. A coluna nasceu NOT NULL
-- na migration de 2026-07-16 e passa a aceitar nulo; quem consome trata o nulo como
-- "turma de espera ausente na escola" (cena 05).
ALTER TABLE public.school_pacto_sync
  ALTER COLUMN dourinho_import_class_group_id DROP NOT NULL;

COMMENT ON COLUMN public.school_pacto_sync.secret_id IS
  'Id do segredo em vault.secrets. R1: a chave da Pacto nunca vive em coluna do schema public.';
COMMENT ON COLUMN public.school_pacto_sync.deactivation_limit_pct IS
  'Trava B: acima deste percentual de desativações a rodada não aplica nada, pausa a integração e notifica o admin Azulia. Não existe tela de "aplicar mesmo assim".';

-- `school_pacto_sync` continua sem policy de INSERT/UPDATE para authenticated. É
-- deliberado (pendências, SEG-14): ninguém muda o próprio empresa_id nem a credencial
-- pela API do PostgREST. A escrita passa por server function com service role.

-- ---------------------------------------------------------------------------
-- 3) Token do webhook — um por academia, guardado como hash
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.pacto_webhook_tokens (
  id           uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id    uuid NOT NULL REFERENCES public.schools(id) ON DELETE CASCADE,
  -- sha256 do token, em hexadecimal. O token em claro aparece uma única vez, na tela
  -- do admin (cena 04), e não volta nem para o suporte da Azulia.
  token_sha256 text NOT NULL UNIQUE,
  -- os primeiros caracteres, só para a tela dizer ".../pacto-webhook/azw_7f3a...."
  token_prefix text NOT NULL,
  created_at   timestamptz NOT NULL DEFAULT now(),
  created_by   uuid,
  revoked_at   timestamptz,
  -- rotação: o token antigo vale por mais 48 h, tempo de o admin colar o novo no
  -- painel da Pacto sem perder nenhum cadastro no intervalo
  grace_until  timestamptz
);

CREATE INDEX IF NOT EXISTS pacto_webhook_tokens_school_idx
  ON public.pacto_webhook_tokens (school_id, created_at DESC);

ALTER TABLE public.pacto_webhook_tokens ENABLE ROW LEVEL SECURITY;

-- Sem policy e sem grant: nem anon nem authenticated leem esta tabela. Quem precisa do
-- prefixo e das datas recebe pela server function, que roda com service role.
REVOKE ALL ON public.pacto_webhook_tokens FROM anon, authenticated;
GRANT ALL ON public.pacto_webhook_tokens TO service_role;

-- ---------------------------------------------------------------------------
-- 4) Eventos do webhook — campos selecionados numa tabela, PII noutra
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.pacto_webhook_events (
  id             uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id      uuid NOT NULL REFERENCES public.schools(id) ON DELETE CASCADE,
  received_at    timestamptz NOT NULL DEFAULT now(),
  event_type     text NOT NULL,
  -- matrícula na Pacto (matriculaZW), como texto para casar com students.external_id
  external_id    text,
  student_name   text,
  student_id     uuid REFERENCES public.students(id) ON DELETE SET NULL,
  status         text NOT NULL,
  -- por que foi ignorado ou o que falhou; texto para o operador
  detail         text,
  token_id       uuid REFERENCES public.pacto_webhook_tokens(id) ON DELETE SET NULL,
  reprocessed_at timestamptz
);

ALTER TABLE public.pacto_webhook_events
  DROP CONSTRAINT IF EXISTS pacto_webhook_events_status_check;
ALTER TABLE public.pacto_webhook_events
  ADD CONSTRAINT pacto_webhook_events_status_check
  CHECK (status = ANY (ARRAY['processed'::text, 'duplicate'::text, 'ignored'::text, 'error'::text]));

CREATE INDEX IF NOT EXISTS pacto_webhook_events_school_recent_idx
  ON public.pacto_webhook_events (school_id, received_at DESC);

ALTER TABLE public.pacto_webhook_events ENABLE ROW LEVEL SECURITY;

-- A tela de integração é "somente admin Azulia" (cena 05). A leitura acompanha.
DROP POLICY IF EXISTS pacto_webhook_events_select_admin ON public.pacto_webhook_events;
CREATE POLICY pacto_webhook_events_select_admin
  ON public.pacto_webhook_events
  FOR SELECT TO authenticated
  USING (is_azulia_admin());

REVOKE ALL ON public.pacto_webhook_events FROM anon;
REVOKE INSERT, UPDATE, DELETE ON public.pacto_webhook_events FROM authenticated;
GRANT SELECT ON public.pacto_webhook_events TO authenticated;
GRANT ALL ON public.pacto_webhook_events TO service_role;

-- Corpo bruto do evento. Contém PII (nome, e-mail, telefone, nascimento) e pode ecoar
-- cabeçalhos de autenticação. Fica fechado: nenhuma policy, nenhum grant fora do
-- service role. É o que a cena 05 chama de "tabela fechada".
CREATE TABLE IF NOT EXISTS public.pacto_webhook_event_payloads (
  event_id uuid PRIMARY KEY REFERENCES public.pacto_webhook_events(id) ON DELETE CASCADE,
  payload  jsonb NOT NULL,
  headers  jsonb
);

ALTER TABLE public.pacto_webhook_event_payloads ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.pacto_webhook_event_payloads FROM anon, authenticated;
GRANT ALL ON public.pacto_webhook_event_payloads TO service_role;

-- ---------------------------------------------------------------------------
-- 5) Rodadas de sincronização — dado de apuração, não de interface
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.pacto_sync_runs (
  id          uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id   uuid NOT NULL REFERENCES public.schools(id) ON DELETE CASCADE,
  kind        text NOT NULL,
  status      text NOT NULL,
  started_at  timestamptz NOT NULL DEFAULT now(),
  finished_at timestamptz,
  -- contadores do plano da rodada (os quatro baldes da cena 06)
  listed_count      integer NOT NULL DEFAULT 0,
  created_count     integer NOT NULL DEFAULT 0,
  deactivated_count integer NOT NULL DEFAULT 0,
  unchanged_count   integer NOT NULL DEFAULT 0,
  ignored_count     integer NOT NULL DEFAULT 0,
  -- false quando a rodada só simulou (prévia) ou quando uma trava impediu a escrita
  applied     boolean NOT NULL DEFAULT false,
  -- o plano em si: é o que quem investiga a pausa da madrugada vai ler
  plan        jsonb,
  message     text
);

ALTER TABLE public.pacto_sync_runs
  DROP CONSTRAINT IF EXISTS pacto_sync_runs_kind_check;
ALTER TABLE public.pacto_sync_runs
  ADD CONSTRAINT pacto_sync_runs_kind_check
  CHECK (kind = ANY (ARRAY['initial_load'::text, 'reconciliation'::text, 'manual'::text]));

ALTER TABLE public.pacto_sync_runs
  DROP CONSTRAINT IF EXISTS pacto_sync_runs_status_check;
ALTER TABLE public.pacto_sync_runs
  ADD CONSTRAINT pacto_sync_runs_status_check
  -- `partial` é a trava A: listagem incompleta descarta o balde de desativação inteiro
  -- e a rodada termina parcial, sem avisar ninguém — não houve risco.
  -- `paused` é a trava B: volume anômalo, nada aplicado, admin Azulia notificado.
  CHECK (status = ANY (ARRAY['running'::text, 'ok'::text, 'partial'::text, 'paused'::text, 'error'::text]));

CREATE INDEX IF NOT EXISTS pacto_sync_runs_school_recent_idx
  ON public.pacto_sync_runs (school_id, started_at DESC);

ALTER TABLE public.pacto_sync_runs ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS pacto_sync_runs_select_admin ON public.pacto_sync_runs;
CREATE POLICY pacto_sync_runs_select_admin
  ON public.pacto_sync_runs
  FOR SELECT TO authenticated
  USING (is_azulia_admin());

REVOKE ALL ON public.pacto_sync_runs FROM anon;
REVOKE INSERT, UPDATE, DELETE ON public.pacto_sync_runs FROM authenticated;
GRANT SELECT ON public.pacto_sync_runs TO authenticated;
GRANT ALL ON public.pacto_sync_runs TO service_role;

ALTER TABLE public.school_pacto_sync
  DROP CONSTRAINT IF EXISTS school_pacto_sync_paused_run_fk;
ALTER TABLE public.school_pacto_sync
  ADD CONSTRAINT school_pacto_sync_paused_run_fk
  FOREIGN KEY (paused_run_id) REFERENCES public.pacto_sync_runs(id) ON DELETE SET NULL;

-- ---------------------------------------------------------------------------
-- 6) Tipos de notificação novos
-- ---------------------------------------------------------------------------
-- `student_created` e `students_imported` já existem e continuam servindo à carga
-- inicial. Faltavam os dois da integração: a fila de alocação (cena 09, agregada para
-- não virar enxurrada) e a pausa automática (cena 07).
ALTER TABLE public.notifications
  DROP CONSTRAINT IF EXISTS notifications_type_check;

ALTER TABLE public.notifications
  ADD CONSTRAINT notifications_type_check
  CHECK (type = ANY (ARRAY[
    'evaluation_submitted'::text, 'evaluation_approved'::text, 'evaluation_rejected'::text,
    'evaluation_overdue'::text, 'student_created'::text, 'students_imported'::text,
    'student_low_frequency'::text, 'student_missing_evaluation'::text,
    'attendance_registered'::text, 'class_low_frequency'::text, 'student_absence_streak'::text,
    'student_phase3'::text, 'student_progression'::text, 'module_completed'::text,
    'certificate_issued'::text, 'module_published'::text, 'mural_post_created'::text,
    'member_invited'::text, 'member_joined'::text, 'post_commented'::text, 'post_liked'::text,
    'challenge_published'::text, 'campaign_published'::text, 'material_published'::text,
    'update_published'::text, 'period_started'::text, 'period_ending'::text,
    'enrollment_renewal_due'::text,
    -- novos, desta migration
    'students_pending_allocation'::text,
    'integration_paused'::text
  ]));

-- ---------------------------------------------------------------------------
-- 7) Turma de espera por academia — a integração precisa saber onde pousar
-- ---------------------------------------------------------------------------
-- A turma de espera já existe como conceito (`class_groups.holding_kind =
-- 'pending_distribution'`). Esta função resolve qual é a da academia e é o único lugar
-- que a integração consulta: se devolver nulo, o evento é registrado com erro em vez de
-- criar o aluno em turma errada (cena 05, linha "turma de espera ausente na escola").
CREATE OR REPLACE FUNCTION public.get_holding_class_group_id(
  p_school_id uuid,
  p_audience  text DEFAULT 'child'
)
RETURNS uuid
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = public
AS $fn$
  SELECT cg.id
  FROM public.class_groups cg
  WHERE cg.school_id = p_school_id
    AND cg.is_holding_class
    AND cg.holding_kind = 'pending_distribution'
    AND (cg.holding_audience IS NULL OR cg.holding_audience = p_audience)
    AND cg.is_active
  ORDER BY (cg.holding_audience = p_audience) DESC NULLS LAST, cg.created_at
  LIMIT 1;
$fn$;

-- R7: search_path fixo e volatilidade explícita acima. Aqui, quem pode executar.
REVOKE EXECUTE ON FUNCTION public.get_holding_class_group_id(uuid, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.get_holding_class_group_id(uuid, text) TO authenticated, service_role;

-- ---------------------------------------------------------------------------
-- 8) Cofre: gravar e ler a chave da Pacto sem que ela passe pelo schema public
-- ---------------------------------------------------------------------------
-- O PostgREST só expõe o schema `public`, então `vault.create_secret` não é
-- alcançável direto pelo cliente. Estas duas funções são a ponte — e o `GRANT`
-- delas é só para `service_role`, isto é, só para server function. Nenhum
-- caminho autenticado chega até aqui.

CREATE OR REPLACE FUNCTION public.pacto_set_credential(
  p_school_id    uuid,
  p_empresa_id   integer,
  p_api_base_url text,
  p_secret       text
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
  v_last4     text;
BEGIN
  IF p_secret IS NULL OR length(btrim(p_secret)) < 8 THEN
    RAISE EXCEPTION 'chave da Pacto muito curta';
  END IF;

  SELECT secret_id INTO v_existing
  FROM public.school_pacto_sync
  WHERE school_id = p_school_id;

  v_last4 := right(btrim(p_secret), 4);

  IF v_existing IS NULL THEN
    v_secret_id := vault.create_secret(
      btrim(p_secret),
      'pacto_api_key_' || p_school_id::text,
      'Chave da API Pacto da academia ' || p_school_id::text
    );
  ELSE
    -- Substituir a chave reaproveita o mesmo segredo: o id fica estável e não
    -- deixa órfão no cofre a cada troca.
    PERFORM vault.update_secret(v_existing, btrim(p_secret));
    v_secret_id := v_existing;
  END IF;

  INSERT INTO public.school_pacto_sync AS s
    (school_id, empresa_id, api_base_url, secret_id, api_key_last4, api_key_set_at)
  VALUES
    (p_school_id, p_empresa_id, p_api_base_url, v_secret_id, v_last4, now())
  ON CONFLICT (school_id) DO UPDATE SET
    empresa_id     = EXCLUDED.empresa_id,
    api_base_url   = EXCLUDED.api_base_url,
    secret_id      = EXCLUDED.secret_id,
    api_key_last4  = EXCLUDED.api_key_last4,
    api_key_set_at = EXCLUDED.api_key_set_at,
    -- trocar a chave invalida o veredito do teste anterior
    connection_ok  = NULL,
    connection_checked_at = NULL,
    connection_students_visible = NULL;
END;
$fn$;

REVOKE EXECUTE ON FUNCTION public.pacto_set_credential(uuid, integer, text, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.pacto_set_credential(uuid, integer, text, text) TO service_role;

CREATE OR REPLACE FUNCTION public.pacto_get_credential(p_school_id uuid)
RETURNS text
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = public
AS $fn$
  SELECT v.decrypted_secret
  FROM public.school_pacto_sync s
  JOIN vault.decrypted_secrets v ON v.id = s.secret_id
  WHERE s.school_id = p_school_id;
$fn$;

REVOKE EXECUTE ON FUNCTION public.pacto_get_credential(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.pacto_get_credential(uuid) TO service_role;

COMMIT;
