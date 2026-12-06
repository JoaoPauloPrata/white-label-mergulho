-- Integração Next Fit — por academia, espelho da integração Tecnofit, só com a
-- conciliação de alunos.
--
-- NÃO APLICADA. Escrita em 2026-12-02 só a partir do swagger da API Pública da
--    Next Fit ("Swagger API Pública Next Fit", OpenAPI 3.0.1, v1), sem conta de
--    teste. Aplicar em produção é pedido explícito do dono, item a item (AGENTS.md,
--    seção 2). Não depende das migrations da EVO nem da Tecnofit.
--    Validação: azulia-integracao-evo/verificacao/migration-nextfit/rodar.sh (Docker).
--    Reversão:  azulia-integracao-evo/verificacao/migration-nextfit/reverter.sql.
--
-- Cada escola é um cliente da Azulia com a SUA Api Key da Next Fit (cabeçalho
-- X-Api-Key). Tudo é por `school_id`, como `school_tecnofit_sync`. Quem lê e escreve
-- estas tabelas é a mesma API .NET da EVO e da Tecnofit (`azulia-integracao-evo/`),
-- com service role — a conciliação diária roda como worker dela.
--
-- Tabela a tabela, em relação à Tecnofit:
--   school_tecnofit_sync           → school_nextfit_sync (sem catraca nem unidade; o
--                                    escopo "natação" é por PLANO, não por modalidade —
--                                    a API não tem endpoint que dê nome à modalidade)
--   tecnofit_set/get_credential    → nextfit_set/get_credential (só a Api Key)
--   tecnofit_turnstile_events      → (nenhum: a API Pública da Next Fit não tem acessos)
--   tecnofit_sync_runs             → nextfit_sync_runs
--   tecnofit_student_map           → nextfit_student_map
--   attendances / RPC da catraca   → intocadas
--
-- `schools.integration_vendor` já aceita 'nextfit' desde 20260818000000.
--
-- Critérios de segurança respeitados (AGENTS.md, seção 5):
--   R1 — a Api Key vai para o cofre; o schema public guarda só o ponteiro e os 4
--        últimos caracteres.
--   R3 — nenhum INSERT liberado para authenticated; nenhum WITH CHECK (true).
--   R5/R6 — a escrita não tem policy para authenticated: passa pela API com service role.
--   R7 — toda função com search_path fixo e volatilidade explícita.
--   SEG-15 — toda função que toca segredo tem EXECUTE revogado de anon E
--   authenticated explicitamente.

BEGIN;

-- ---------------------------------------------------------------------------
-- 1) Configuração por academia
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.school_nextfit_sync (
  school_id uuid PRIMARY KEY REFERENCES public.schools(id) ON DELETE CASCADE,

  -- Credencial. O swagger não traz `servers`: o endereço padrão é PROVISÓRIO, a
  -- confirmar com a Next Fit, e a tela deixa trocá-lo. A API .NET só manda a chave
  -- a https://*.nextfit.com.br — o CHECK abaixo repete a regra no banco.
  api_base_url   text NOT NULL DEFAULT 'https://api.nextfit.com.br',
  secret_id      uuid,
  api_key_last4  text,
  api_key_set_at timestamptz,

  -- Resultado do "Testar conexão": só o veredito, nunca o corpo da resposta.
  connection_ok               boolean,
  connection_checked_at       timestamptz,
  connection_students_visible integer,

  -- Liga/desliga. Nasce desligado.
  reconciliation_active boolean NOT NULL DEFAULT false,

  -- Trava B.
  paused_at              timestamptz,
  paused_reason          text,
  paused_run_id          uuid,
  deactivation_limit_pct integer NOT NULL DEFAULT 20,

  -- Escopo "natação": planos da Next Fit (GET /api/v1/ContratoBase). Os nomes ficam
  -- guardados para a tela não precisar chamar a Next Fit só para desenhar a escolha.
  contract_base_ids   bigint[] NOT NULL DEFAULT '{}',
  contract_base_names text[]   NOT NULL DEFAULT '{}',

  -- Filtro de idade — só afeta matrícula NOVA.
  age_filter_active  boolean NOT NULL DEFAULT false,
  age_filter_max_age integer,

  -- Rodadas. Por ora toda rodada é completa (a incremental por DataAlteracao fica
  -- para quando uma academia grande precisar).
  last_reconciliation_at timestamptz,
  last_full_sweep_at     timestamptz,

  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),

  CONSTRAINT school_nextfit_sync_base_url_check
    CHECK (api_base_url ~ '^https://([a-z0-9-]+\.)*nextfit\.com\.br$'),
  CONSTRAINT school_nextfit_sync_last4_check
    CHECK (api_key_last4 IS NULL OR api_key_last4 ~ '^[A-Za-z0-9]{4}$'),
  CONSTRAINT school_nextfit_sync_deactivation_limit_check
    CHECK (deactivation_limit_pct BETWEEN 1 AND 100),
  CONSTRAINT school_nextfit_sync_contract_bases_check
    CHECK (cardinality(contract_base_ids) = cardinality(contract_base_names)),
  CONSTRAINT school_nextfit_sync_age_filter_check
    CHECK ((age_filter_active = false AND age_filter_max_age IS NULL)
        OR (age_filter_active = true AND age_filter_max_age BETWEEN 0 AND 120))
  -- Sem CHECK cruzando colunas que a API grava em separado (ex.: "conciliação
  -- exige plano marcado"): a API grava por upsert parcial do PostgREST, e o Postgres
  -- avalia o CHECK na linha PROPOSTA pelo INSERT — com os defaults nas colunas
  -- ausentes — antes do ON CONFLICT. Essa regra vive na API (EndpointsNextFit).
);

COMMENT ON TABLE public.school_nextfit_sync IS
  'Integração Next Fit por academia. Escrita só pela API .NET (service role); leitura por admin Azulia e membros da escola, como school_tecnofit_sync.';
COMMENT ON COLUMN public.school_nextfit_sync.secret_id IS
  'Id do segredo em vault.secrets (a Api Key). R1: a credencial da Next Fit nunca vive em coluna do schema public.';
COMMENT ON COLUMN public.school_nextfit_sync.deactivation_limit_pct IS
  'Trava B: acima deste percentual de desativações a rodada não aplica nada, pausa a integração e notifica o admin Azulia.';

CREATE INDEX IF NOT EXISTS school_nextfit_sync_reconciliation_idx
  ON public.school_nextfit_sync (school_id)
  WHERE reconciliation_active AND paused_at IS NULL AND secret_id IS NOT NULL;

ALTER TABLE public.school_nextfit_sync ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS school_nextfit_sync_select_admin_or_member ON public.school_nextfit_sync;
CREATE POLICY school_nextfit_sync_select_admin_or_member
  ON public.school_nextfit_sync
  FOR SELECT TO authenticated
  USING (
    is_azulia_admin()
    OR school_id = ANY (get_my_school_ids())
  );

REVOKE ALL ON public.school_nextfit_sync FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.school_nextfit_sync FROM authenticated;
GRANT SELECT ON public.school_nextfit_sync TO authenticated;
GRANT ALL ON public.school_nextfit_sync TO service_role;

-- ---------------------------------------------------------------------------
-- 2) Rodadas de sincronização
-- ---------------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.nextfit_sync_runs (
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
  -- O plano no formato da prévia. A rodada roda em segundo plano, e é daqui que a
  -- tela lê o resultado.
  plan        jsonb,
  message     text,
  -- requisições à Next Fit gastas nesta rodada
  api_calls   integer NOT NULL DEFAULT 0,
  created_by  uuid,

  CONSTRAINT nextfit_sync_runs_kind_check
    CHECK (kind = ANY (ARRAY['preview'::text, 'initial_load'::text, 'full_sweep'::text, 'manual'::text])),
  CONSTRAINT nextfit_sync_runs_status_check
    CHECK (status = ANY (ARRAY['running'::text, 'ok'::text, 'partial'::text, 'paused'::text, 'error'::text]))
);

CREATE INDEX IF NOT EXISTS nextfit_sync_runs_school_recent_idx
  ON public.nextfit_sync_runs (school_id, started_at DESC);

ALTER TABLE public.nextfit_sync_runs ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS nextfit_sync_runs_select_admin ON public.nextfit_sync_runs;
CREATE POLICY nextfit_sync_runs_select_admin
  ON public.nextfit_sync_runs
  FOR SELECT TO authenticated
  USING (is_azulia_admin());

REVOKE ALL ON public.nextfit_sync_runs FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.nextfit_sync_runs FROM authenticated;
GRANT SELECT ON public.nextfit_sync_runs TO authenticated;
GRANT ALL ON public.nextfit_sync_runs TO service_role;

ALTER TABLE public.school_nextfit_sync
  DROP CONSTRAINT IF EXISTS school_nextfit_sync_paused_run_fk;
ALTER TABLE public.school_nextfit_sync
  ADD CONSTRAINT school_nextfit_sync_paused_run_fk
  FOREIGN KEY (paused_run_id) REFERENCES public.nextfit_sync_runs(id) ON DELETE SET NULL;

-- ---------------------------------------------------------------------------
-- 3) Mapa de identidade — pela PESSOA (id do cliente), nunca pelo contrato
-- ---------------------------------------------------------------------------
-- O id do contrato do cliente muda na renovação. Casar por ele faz uma renovação
-- criar um duplicado E desativar o original na mesma rodada (FUNC-33).
CREATE TABLE IF NOT EXISTS public.nextfit_student_map (
  id                         uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id                  uuid NOT NULL REFERENCES public.schools(id) ON DELETE CASCADE,
  nextfit_client_id          bigint NOT NULL,
  azulia_student_id          uuid NOT NULL REFERENCES public.students(id) ON DELETE CASCADE,
  -- último contrato visto, só informativo
  nextfit_client_contract_id bigint,
  synced_at                  timestamptz NOT NULL DEFAULT now(),

  CONSTRAINT nextfit_student_map_school_client_key  UNIQUE (school_id, nextfit_client_id),
  CONSTRAINT nextfit_student_map_school_student_key UNIQUE (school_id, azulia_student_id)
);

ALTER TABLE public.nextfit_student_map ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS nextfit_student_map_select_admin_or_member ON public.nextfit_student_map;
CREATE POLICY nextfit_student_map_select_admin_or_member
  ON public.nextfit_student_map
  FOR SELECT TO authenticated
  USING (
    is_azulia_admin()
    OR school_id = ANY (get_my_school_ids())
  );

REVOKE ALL ON public.nextfit_student_map FROM anon;
REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON public.nextfit_student_map FROM authenticated;
GRANT SELECT ON public.nextfit_student_map TO authenticated;
GRANT ALL ON public.nextfit_student_map TO service_role;

-- ---------------------------------------------------------------------------
-- 4) Cofre — a Api Key
-- ---------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION public.nextfit_set_credential(
  p_school_id    uuid,
  p_api_key      text,
  p_api_base_url text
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
  v_chave     text := btrim(coalesce(p_api_key, ''));
  v_alnum     text;
BEGIN
  IF length(v_chave) < 8 THEN
    RAISE EXCEPTION 'Api Key da Next Fit muito curta';
  END IF;

  SELECT secret_id INTO v_existing
  FROM public.school_nextfit_sync
  WHERE school_id = p_school_id;

  IF v_existing IS NULL THEN
    v_secret_id := vault.create_secret(
      v_chave,
      'nextfit_api_key_' || p_school_id::text,
      'Api Key da Next Fit da academia ' || p_school_id::text
    );
  ELSE
    PERFORM vault.update_secret(v_existing, v_chave);
    v_secret_id := v_existing;
  END IF;

  v_alnum := regexp_replace(v_chave, '[^A-Za-z0-9]', '', 'g');

  -- O endereço passa pelo CHECK da tabela: fora de *.nextfit.com.br, nada é gravado.
  INSERT INTO public.school_nextfit_sync AS s
    (school_id, api_base_url, secret_id, api_key_last4, api_key_set_at)
  VALUES
    (p_school_id, coalesce(nullif(btrim(p_api_base_url), ''), 'https://api.nextfit.com.br'), v_secret_id,
     CASE WHEN length(v_alnum) >= 4 THEN right(v_alnum, 4) END, now())
  ON CONFLICT (school_id) DO UPDATE SET
    api_base_url          = EXCLUDED.api_base_url,
    secret_id             = EXCLUDED.secret_id,
    api_key_last4         = EXCLUDED.api_key_last4,
    api_key_set_at        = EXCLUDED.api_key_set_at,
    connection_ok         = NULL,
    connection_checked_at = NULL,
    connection_students_visible = NULL,
    updated_at            = now();
END;
$fn$;

REVOKE EXECUTE ON FUNCTION public.nextfit_set_credential(uuid, text, text) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION public.nextfit_set_credential(uuid, text, text) FROM anon, authenticated;
GRANT EXECUTE ON FUNCTION public.nextfit_set_credential(uuid, text, text) TO service_role;

-- Devolve a Api Key em claro. Só a API .NET chama.
CREATE OR REPLACE FUNCTION public.nextfit_get_credential(p_school_id uuid)
RETURNS text
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = public
AS $fn$
  SELECT v.decrypted_secret
  FROM public.school_nextfit_sync s
  JOIN vault.decrypted_secrets v ON v.id = s.secret_id
  WHERE s.school_id = p_school_id;
$fn$;

REVOKE EXECUTE ON FUNCTION public.nextfit_get_credential(uuid) FROM PUBLIC;
REVOKE EXECUTE ON FUNCTION public.nextfit_get_credential(uuid) FROM anon, authenticated;
GRANT EXECUTE ON FUNCTION public.nextfit_get_credential(uuid) TO service_role;

COMMIT;
