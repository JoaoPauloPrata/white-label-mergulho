\set ON_ERROR_STOP on
-- O reverter.sql recusa enquanto houver presença da catraca Tecnofit; depois de
-- limpá-la, desfaz tudo e deixa a EVO como estava.
DO $$ BEGIN
  PERFORM register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                        '2026-10-06', '08:20', '{}', 'tecnofit_turnstile');
END $$;
DO $$ BEGIN
  BEGIN
    -- a mesma checagem que abre o reverter.sql
    IF EXISTS (SELECT 1 FROM public.attendances WHERE source = 'tecnofit_turnstile') THEN
      RAISE EXCEPTION 'há presenças com source=tecnofit_turnstile';
    END IF;
    RAISE EXCEPTION 'a presença da Tecnofit não foi detectada';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM NOT LIKE 'há presenças%' THEN RAISE; END IF;
  END;
END $$;
DELETE FROM attendances WHERE source = 'tecnofit_turnstile';

\i /teste/reverter.sql

DO $$ DECLARE r jsonb; BEGIN
  IF to_regclass('public.school_tecnofit_sync') IS NOT NULL THEN RAISE EXCEPTION 'tabela da Tecnofit sobrou'; END IF;
  IF (SELECT count(*) FROM vault.secrets WHERE name LIKE 'tecnofit_%') <> 0 THEN RAISE EXCEPTION 'segredo da Tecnofit sobrou no cofre'; END IF;
  IF to_regclass('public.school_evo_sync') IS NULL THEN RAISE EXCEPTION 'a reversão levou a EVO junto'; END IF;

  r := register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                     '2026-10-06', '08:20', '{}', 'evo_turnstile');
  IF r->>'situacao' <> 'registrada' THEN RAISE EXCEPTION 'EVO quebrou depois da reversão: %', r; END IF;
  DELETE FROM attendances;

  BEGIN
    PERFORM register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                          '2026-10-06', '08:20', '{}', 'tecnofit_turnstile');
    RAISE EXCEPTION 'origem tecnofit continuou aceita';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM NOT LIKE 'origem de catraca inválida%' THEN RAISE; END IF;
  END;
END $$;
SELECT 'ok 8 reversao' AS verificacao;
