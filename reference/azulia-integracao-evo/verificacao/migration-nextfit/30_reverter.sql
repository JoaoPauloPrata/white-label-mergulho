\set ON_ERROR_STOP on
\i /teste/reverter.sql

DO $$ BEGIN
  IF to_regclass('public.school_nextfit_sync') IS NOT NULL
    OR to_regclass('public.nextfit_sync_runs') IS NOT NULL
    OR to_regclass('public.nextfit_student_map') IS NOT NULL
    THEN RAISE EXCEPTION 'tabela da Next Fit sobrou'; END IF;
  IF (SELECT count(*) FROM vault.secrets WHERE name LIKE 'nextfit_%') <> 0 THEN RAISE EXCEPTION 'segredo da Next Fit sobrou no cofre'; END IF;
  IF (SELECT count(*) FROM students) <> 1 THEN RAISE EXCEPTION 'a reversão apagou aluno'; END IF;
END $$;
SELECT 'ok 6 reversao' AS verificacao;
