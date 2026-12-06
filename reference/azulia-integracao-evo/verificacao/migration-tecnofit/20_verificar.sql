\set ON_ERROR_STOP on
-- Dados: duas escolas Tecnofit, um admin, um professor da escola A.
INSERT INTO schools (id, name, integration_vendor) VALUES
  ('a0000000-0000-0000-0000-00000000000a', 'Escola A', 'tecnofit'),
  ('b0000000-0000-0000-0000-00000000000b', 'Escola B', 'tecnofit');
INSERT INTO azulia_admins VALUES ('ad000000-0000-0000-0000-0000000000ad');
INSERT INTO school_members (school_id, user_id, role) VALUES ('a0000000-0000-0000-0000-00000000000a', 'e0000000-0000-0000-0000-00000000000e', 'teacher');
INSERT INTO academic_levels (id, is_adult) VALUES ('1e000000-0000-0000-0000-0000000001e1', false);
INSERT INTO class_groups (id, school_id, academic_level_id, name) VALUES
  ('c0000000-0000-0000-0000-00000000000c', 'a0000000-0000-0000-0000-00000000000a', '1e000000-0000-0000-0000-0000000001e1', 'Infantil 1');
INSERT INTO class_schedules (class_group_id, weekday, start_time, end_time) VALUES
  ('c0000000-0000-0000-0000-00000000000c', 2, '08:30', '09:15');  -- terça
INSERT INTO students (id, school_id, full_name, external_id) VALUES
  ('5d000000-0000-0000-0000-0000000005d1', 'a0000000-0000-0000-0000-00000000000a', 'Ana', '500');
INSERT INTO enrollments (class_group_id, student_id) VALUES ('c0000000-0000-0000-0000-00000000000c', '5d000000-0000-0000-0000-0000000005d1');

-- 1) Cofre: o par vai junto, como JSON; last4 é da API_KEY e só alfanumérico;
--    trocar a chave mantém o segredo (sem órfão) e zera o veredito do teste.
SELECT tecnofit_set_credential('a0000000-0000-0000-0000-00000000000a', 'pk_tf1111111111111234', 'sk_tfaaaaaaaaaaaaaaaaaaaaa', 7, 'Matriz');
DO $$ DECLARE par jsonb; BEGIN
  IF (SELECT api_key_last4 FROM school_tecnofit_sync WHERE school_id = 'a0000000-0000-0000-0000-00000000000a') <> '1234'
    THEN RAISE EXCEPTION 'last4 errado'; END IF;
  par := tecnofit_get_credential('a0000000-0000-0000-0000-00000000000a')::jsonb;
  IF par->>'api_key' <> 'pk_tf1111111111111234' OR par->>'api_secret' <> 'sk_tfaaaaaaaaaaaaaaaaaaaaa'
    THEN RAISE EXCEPTION 'cofre não devolveu o par: %', par; END IF;
  IF (SELECT tecnofit_company_id FROM school_tecnofit_sync WHERE school_id = 'a0000000-0000-0000-0000-00000000000a') <> 7
    THEN RAISE EXCEPTION 'unidade não gravada'; END IF;
END $$;
UPDATE school_tecnofit_sync SET connection_ok = true WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
SELECT tecnofit_set_credential('a0000000-0000-0000-0000-00000000000a', 'pk_tf9999999999999999', 'sk_tfbbbbbbbbbbbbbbbbbbbbb', NULL, NULL);
DO $$ BEGIN
  IF (SELECT count(*) FROM vault.secrets) <> 1 THEN RAISE EXCEPTION 'trocar a chave deixou segredo órfão'; END IF;
  IF (SELECT connection_ok FROM school_tecnofit_sync WHERE school_id = 'a0000000-0000-0000-0000-00000000000a') IS NOT NULL
    THEN RAISE EXCEPTION 'trocar a chave não zerou o veredito'; END IF;
  BEGIN
    PERFORM tecnofit_set_credential('a0000000-0000-0000-0000-00000000000a', 'pk_tf1', 'sk_tfbbbbbbbbbbbbbbbbbbbbb', NULL, NULL);
    RAISE EXCEPTION 'chave curta foi aceita';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM NOT LIKE 'API_KEY%' THEN RAISE; END IF;
  END;
END $$;
SELECT 'ok 1 cofre' AS verificacao;

-- 2) Regras da configuração.
DO $$ BEGIN
  BEGIN
    UPDATE school_tecnofit_sync SET modality_ids = '{1,2}', modality_names = '{Natação}' WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
    RAISE EXCEPTION 'ids e nomes de modalidade descasados foram aceitos';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    UPDATE school_tecnofit_sync SET polling_interval_minutes = 1 WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
    RAISE EXCEPTION 'intervalo de 1 minuto foi aceito';
  EXCEPTION WHEN check_violation THEN NULL; END;
  UPDATE school_tecnofit_sync SET turnstile_active = true, auto_attendance_active = true,
         modality_ids = '{6}', modality_names = '{Natação}'
   WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
  -- O jeito que a API grava: upsert PARCIAL (só a coluna do clique). Nenhum CHECK
  -- pode cruzar colunas, porque o Postgres o avalia na linha proposta, com defaults.
  INSERT INTO school_tecnofit_sync (school_id, auto_attendance_active)
    VALUES ('a0000000-0000-0000-0000-00000000000a', false)
    ON CONFLICT (school_id) DO UPDATE SET auto_attendance_active = EXCLUDED.auto_attendance_active;
  INSERT INTO school_tecnofit_sync (school_id, auto_attendance_active)
    VALUES ('a0000000-0000-0000-0000-00000000000a', true)
    ON CONFLICT (school_id) DO UPDATE SET auto_attendance_active = EXCLUDED.auto_attendance_active;
  INSERT INTO school_tecnofit_sync (school_id, modality_ids, modality_names)
    VALUES ('a0000000-0000-0000-0000-00000000000a', '{6,7}', '{Natação,Hidro}')
    ON CONFLICT (school_id) DO UPDATE SET modality_ids = EXCLUDED.modality_ids, modality_names = EXCLUDED.modality_names;
  INSERT INTO school_tecnofit_sync (school_id, polling_interval_minutes, polling_window_start, polling_window_end)
    VALUES ('a0000000-0000-0000-0000-00000000000a', 10, '05:00', '23:00')
    ON CONFLICT (school_id) DO UPDATE SET polling_interval_minutes = EXCLUDED.polling_interval_minutes;
  INSERT INTO school_tecnofit_sync (school_id, age_filter_active, age_filter_max_age)
    VALUES ('a0000000-0000-0000-0000-00000000000a', true, 12)
    ON CONFLICT (school_id) DO UPDATE SET age_filter_active = EXCLUDED.age_filter_active;
  BEGIN
    INSERT INTO tecnofit_sync_runs (school_id, kind, status) VALUES ('a0000000-0000-0000-0000-00000000000a', 'reconciliation', 'ok');
    RAISE EXCEPTION 'rodada incremental foi aceita — na Tecnofit toda rodada é completa';
  EXCEPTION WHEN check_violation THEN NULL; END;
END $$;
SELECT 'ok 2 configuracao' AS verificacao;

-- 3) Passagem repetida: on_conflict (school_id, entry_key) do nothing; NULL não colide.
INSERT INTO tecnofit_turnstile_events (school_id, origin, event_type, status, entry_key) VALUES
  ('a0000000-0000-0000-0000-00000000000a', 'polling', 'turnstile', 'ignored', 'c5|2026-10-06T08:20:00|turnstile')
ON CONFLICT (school_id, entry_key) DO NOTHING;
INSERT INTO tecnofit_turnstile_events (school_id, origin, event_type, status, entry_key) VALUES
  ('a0000000-0000-0000-0000-00000000000a', 'polling', 'turnstile', 'ignored', 'c5|2026-10-06T08:20:00|turnstile')
ON CONFLICT (school_id, entry_key) DO NOTHING;
INSERT INTO tecnofit_turnstile_events (school_id, origin, event_type, status) VALUES
  ('a0000000-0000-0000-0000-00000000000a', 'polling', 'turnstile', 'error'),
  ('a0000000-0000-0000-0000-00000000000a', 'polling', 'turnstile', 'error');
DO $$ BEGIN
  IF (SELECT count(*) FROM tecnofit_turnstile_events) <> 3 THEN RAISE EXCEPTION 'dedup errado: %', (SELECT count(*) FROM tecnofit_turnstile_events); END IF;
END $$;
SELECT 'ok 3 dedup' AS verificacao;

-- 4) A RPC da catraca: Tecnofit grava tecnofit_turnstile; Pacto (sem p_source) e EVO
--    continuam como estavam; origem inventada é recusada; a assinatura é uma só.
DO $$ DECLARE r jsonb; BEGIN
  -- terça 2026-10-06, 08:20 (10 min antes da aula das 08:30)
  r := register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                     '2026-10-06', '08:20', '{"hora":"08:20"}', 'tecnofit_turnstile');
  IF r->>'situacao' <> 'registrada' THEN RAISE EXCEPTION 'tecnofit: %', r; END IF;
  IF (SELECT source FROM attendances LIMIT 1) <> 'tecnofit_turnstile' THEN RAISE EXCEPTION 'origem tecnofit não gravada'; END IF;

  DELETE FROM attendances;
  r := register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                     '2026-10-06', '08:20', '{}');
  IF (SELECT source FROM attendances LIMIT 1) <> 'pacto_turnstile' THEN RAISE EXCEPTION 'default de origem mudou'; END IF;

  DELETE FROM attendances;
  r := register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                     '2026-10-06', '08:20', '{}', 'evo_turnstile');
  IF (SELECT source FROM attendances LIMIT 1) <> 'evo_turnstile' THEN RAISE EXCEPTION 'EVO quebrou'; END IF;
  DELETE FROM attendances;

  BEGIN
    PERFORM register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                          '2026-10-06', '08:20', '{}', 'manual');
    RAISE EXCEPTION 'origem manual foi aceita pela RPC da catraca';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM NOT LIKE 'origem de catraca inválida%' THEN RAISE; END IF;
  END;

  IF (SELECT count(*) FROM pg_proc WHERE proname = 'register_turnstile_attendance') <> 1
    THEN RAISE EXCEPTION 'apareceu uma segunda assinatura da RPC'; END IF;
END $$;
SELECT 'ok 4 catraca' AS verificacao;

-- 5) Privilégios (SEG-15): anon e authenticated não alcançam cofre nem catraca,
--    mesmo com o default privileges concedendo EXECUTE direto.
DO $$
DECLARE f text;
BEGIN
  FOREACH f IN ARRAY ARRAY[
    'tecnofit_set_credential(uuid,text,text,bigint,text)',
    'tecnofit_get_credential(uuid)',
    'register_turnstile_attendance(uuid,uuid,date,time,jsonb,text)'] LOOP
    IF has_function_privilege('anon', 'public.' || f, 'execute') OR has_function_privilege('authenticated', 'public.' || f, 'execute')
      THEN RAISE EXCEPTION 'navegador alcança %', f; END IF;
    IF NOT has_function_privilege('service_role', 'public.' || f, 'execute')
      THEN RAISE EXCEPTION 'service_role perdeu %', f; END IF;
  END LOOP;

  IF has_table_privilege('authenticated', 'public.school_tecnofit_sync', 'insert,update,delete')
    OR has_table_privilege('authenticated', 'public.tecnofit_student_map', 'insert,update,delete')
    OR has_table_privilege('authenticated', 'public.tecnofit_sync_runs', 'insert,update,delete')
    OR has_table_privilege('authenticated', 'public.tecnofit_turnstile_events', 'insert,update,delete')
    THEN RAISE EXCEPTION 'authenticated escreve tabela da Tecnofit'; END IF;
  IF has_table_privilege('authenticated', 'public.tecnofit_turnstile_event_payloads', 'select')
    THEN RAISE EXCEPTION 'authenticated lê corpo bruto'; END IF;
  IF has_table_privilege('anon', 'public.school_tecnofit_sync', 'select')
    OR has_table_privilege('anon', 'public.tecnofit_turnstile_events', 'select')
    OR has_table_privilege('anon', 'public.tecnofit_student_map', 'select')
    THEN RAISE EXCEPTION 'anon lê tabela da Tecnofit'; END IF;
END $$;
SELECT 'ok 5 privilegios' AS verificacao;

-- 6) Mapa pela pessoa: um cliente por escola, um aluno por escola.
INSERT INTO tecnofit_student_map (school_id, tecnofit_customer_id, azulia_student_id)
  VALUES ('a0000000-0000-0000-0000-00000000000a', 500, '5d000000-0000-0000-0000-0000000005d1');
DO $$ BEGIN
  BEGIN
    INSERT INTO tecnofit_student_map (school_id, tecnofit_customer_id, azulia_student_id)
      VALUES ('a0000000-0000-0000-0000-00000000000a', 501, '5d000000-0000-0000-0000-0000000005d1');
    RAISE EXCEPTION 'o mesmo aluno ganhou dois clientes';
  EXCEPTION WHEN unique_violation THEN NULL; END;
END $$;
SELECT 'ok 6 mapa' AS verificacao;

-- 7) RLS: o professor da escola A vê a configuração da A e não a da B; log e rodadas só do admin.
INSERT INTO school_tecnofit_sync (school_id) VALUES ('b0000000-0000-0000-0000-00000000000b');
INSERT INTO tecnofit_sync_runs (school_id, kind, status) VALUES ('a0000000-0000-0000-0000-00000000000a', 'preview', 'ok');
SET ROLE authenticated;
SET teste.uid = 'e0000000-0000-0000-0000-00000000000e';
DO $$ BEGIN
  IF (SELECT count(*) FROM school_tecnofit_sync) <> 1 THEN RAISE EXCEPTION 'membro vê % linhas de configuração', (SELECT count(*) FROM school_tecnofit_sync); END IF;
  IF (SELECT school_id FROM school_tecnofit_sync) <> 'a0000000-0000-0000-0000-00000000000a' THEN RAISE EXCEPTION 'membro vê outra escola'; END IF;
  IF (SELECT count(*) FROM tecnofit_turnstile_events) <> 0 THEN RAISE EXCEPTION 'membro vê o log da catraca'; END IF;
  IF (SELECT count(*) FROM tecnofit_sync_runs) <> 0 THEN RAISE EXCEPTION 'membro vê as rodadas'; END IF;
  IF (SELECT count(*) FROM tecnofit_student_map) <> 1 THEN RAISE EXCEPTION 'membro não vê o mapa da própria escola'; END IF;
END $$;
SET teste.uid = 'ad000000-0000-0000-0000-0000000000ad';
DO $$ BEGIN
  IF (SELECT count(*) FROM school_tecnofit_sync) <> 2 THEN RAISE EXCEPTION 'admin não vê todas'; END IF;
  IF (SELECT count(*) FROM tecnofit_turnstile_events) <> 3 THEN RAISE EXCEPTION 'admin não vê o log'; END IF;
  IF (SELECT count(*) FROM tecnofit_sync_runs) <> 1 THEN RAISE EXCEPTION 'admin não vê as rodadas'; END IF;
END $$;
RESET ROLE;
SELECT 'ok 7 rls' AS verificacao;
