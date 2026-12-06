-- REVERTE a migration 20261202000000_nextfit_integracao_por_academia no Azulia.
-- Só com pedido explícito do dono. Apaga TODOS os dados da integração Next Fit
-- (configuração, rodadas, vínculos) e as chaves da Next Fit no cofre. Não toca em
-- alunos: quem entrou pela Next Fit continua no Azulia, com o external_id.

BEGIN;

DELETE FROM vault.secrets WHERE id IN (SELECT secret_id FROM public.school_nextfit_sync WHERE secret_id IS NOT NULL);

DROP FUNCTION IF EXISTS public.nextfit_get_credential(uuid);
DROP FUNCTION IF EXISTS public.nextfit_set_credential(uuid, text, text);

DROP TABLE IF EXISTS public.nextfit_student_map;
ALTER TABLE IF EXISTS public.school_nextfit_sync DROP CONSTRAINT IF EXISTS school_nextfit_sync_paused_run_fk;
DROP TABLE IF EXISTS public.nextfit_sync_runs;
DROP TABLE IF EXISTS public.school_nextfit_sync;

COMMIT;
