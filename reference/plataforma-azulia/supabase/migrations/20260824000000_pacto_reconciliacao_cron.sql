-- Agendamento da reconciliação diária da Pacto (cena 07, 03h20).
--
-- ⚠️ ESTA MIGRATION AINDA NÃO FOI APLICADA em produção (dhpqltasfgcbcmrqokra).
--    Mesma regra da migration de fundação (20260818000000): aplicar depende de
--    pedido explícito do dono. Confira `supabase_migrations.schema_migrations`
--    antes (AGENTS.md, seção 1) e aplique pelo SQL Editor ou MCP.
--
-- O que faltava, documentado em `docs/auditoria/integracao-pacto-estado.md`
-- seção 3 ("a reconciliação diária das 03h20 não existe ainda"): a coluna
-- `reconciliation_active` já ligava a intenção, mas nada chamava a rotina.
-- Agora existe (`supabase/functions/pacto-reconciliacao/index.ts`); esta
-- migration só liga o relógio.
--
-- Como o cron chama a Edge Function:
--   `pg_cron` roda `public.pacto_reconciliacao_invocar()`, que lê um cabeçalho
--   de autorização do cofre (`vault.decrypted_secrets`, nome
--   'pacto_reconciliacao_auth_header') e faz `net.http_post` para a função.
--   A Edge Function usa `verify_jwt` padrão (true, sem entrada em
--   `config.toml` — diferente de `pacto-webhook`, que é chamada de fora pela
--   Pacto e por isso desliga a verificação): por isso o cabeçalho precisa ser
--   um `Authorization: Bearer <chave service_role>` válido.
--
-- Passo manual antes de isto funcionar de verdade — NENHUM segredo real entra
-- em arquivo do workspace (AGENTS.md, regra 3), então este INSERT roda direto
-- no SQL Editor pelo dono, nunca commitado:
--   select vault.create_secret(
--     'Bearer <chave service_role do projeto>',
--     'pacto_reconciliacao_auth_header',
--     'Authorization usado pelo cron da reconciliacao diaria da Pacto'
--   );
--
-- Sem esse segredo, `pacto_reconciliacao_invocar()` grava um WARNING e volta
-- sem chamar nada — não é um erro que derruba o cron, é a mesma cautela do
-- guard de `pg_cron` ausente em FUNC-28 (`20260807000000_func_hardening.sql`).

BEGIN;

CREATE OR REPLACE FUNCTION public.pacto_reconciliacao_invocar()
RETURNS void
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = public
AS $fn$
DECLARE
  v_auth text;
BEGIN
  SELECT decrypted_secret INTO v_auth
  FROM vault.decrypted_secrets
  WHERE name = 'pacto_reconciliacao_auth_header';

  IF v_auth IS NULL THEN
    RAISE WARNING 'pacto_reconciliacao: segredo "pacto_reconciliacao_auth_header" ausente no vault — cron não chamou a Edge Function. Ver docs/auditoria/integracao-pacto-estado.md, secao 3.';
    RETURN;
  END IF;

  PERFORM net.http_post(
    url := 'https://dhpqltasfgcbcmrqokra.supabase.co/functions/v1/pacto-reconciliacao',
    headers := jsonb_build_object('Authorization', v_auth, 'Content-Type', 'application/json'),
    body := '{}'::jsonb
  );
END;
$fn$;

COMMENT ON FUNCTION public.pacto_reconciliacao_invocar() IS
  'Chamada pelo job pg_cron "pacto-reconciliacao-diaria". Le o cabecalho Authorization do vault (nome pacto_reconciliacao_auth_header) e dispara a Edge Function pacto-reconciliacao via pg_net.';

-- R7: search_path fixo e volatilidade explícita acima. Só service_role chama
-- (o cron roda como o dono da função via SECURITY DEFINER; ninguém no schema
-- public precisa executar isto na mão).
REVOKE EXECUTE ON FUNCTION public.pacto_reconciliacao_invocar() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.pacto_reconciliacao_invocar() TO service_role;

-- Mesmo guard duplo de FUNC-28: só agenda se pg_cron E pg_net estiverem
-- habilitados. `pg_net` não estava instalado quando isto foi escrito (ver
-- docs/auditoria/integracao-pacto-estado.md, secao 3) — habilite em
-- Database > Extensions e reaplique este bloco (ou rode o DO $$ ... $$ solto)
-- quando for a hora.
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_cron')
     AND EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_net') THEN
    PERFORM cron.unschedule('pacto-reconciliacao-diaria')
      WHERE EXISTS (SELECT 1 FROM cron.job WHERE jobname = 'pacto-reconciliacao-diaria');

    PERFORM cron.schedule(
      'pacto-reconciliacao-diaria',
      '20 3 * * *',
      $cron$ SELECT public.pacto_reconciliacao_invocar(); $cron$
    );
  ELSE
    RAISE WARNING 'pacto_reconciliacao: pg_cron e/ou pg_net nao habilitados -- job "pacto-reconciliacao-diaria" nao foi agendado. Habilite as extensoes e reaplique este bloco.';
  END IF;
END;
$$;

COMMIT;
