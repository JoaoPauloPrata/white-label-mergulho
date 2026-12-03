\set ON_ERROR_STOP on
-- Dados: duas escolas, um admin, um membro da escola A.
INSERT INTO schools (id, name, integration_vendor) VALUES
  ('a0000000-0000-0000-0000-00000000000a', 'Escola A', 'evo'),
  ('b0000000-0000-0000-0000-00000000000b', 'Escola B', 'evo');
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

-- 1) Cofre: grava, lê, troca a chave mantendo o id; last4 só alfanumérico.
SELECT evo_set_credential('a0000000-0000-0000-0000-00000000000a', 'minhaacademia', 3, 'Matriz', 'ABCD-1234-EFGH-56-7-');
DO $$ BEGIN
  IF (SELECT api_key_last4 FROM school_evo_sync WHERE school_id = 'a0000000-0000-0000-0000-00000000000a') <> 'H567'
    THEN RAISE EXCEPTION 'last4 errado'; END IF;
  IF evo_get_credential('a0000000-0000-0000-0000-00000000000a') <> 'ABCD-1234-EFGH-56-7-'
    THEN RAISE EXCEPTION 'cofre não devolveu a chave'; END IF;
END $$;
UPDATE school_evo_sync SET connection_ok = true WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
SELECT evo_set_credential('a0000000-0000-0000-0000-00000000000a', 'minhaacademia', 3, 'Matriz', 'nova-chave-9999');
DO $$ BEGIN
  IF (SELECT count(*) FROM vault.secrets) <> 1 THEN RAISE EXCEPTION 'trocar a chave deixou segredo órfão'; END IF;
  IF (SELECT connection_ok FROM school_evo_sync WHERE school_id = 'a0000000-0000-0000-0000-00000000000a') IS NOT NULL
    THEN RAISE EXCEPTION 'trocar a chave não zerou o veredito'; END IF;
END $$;
SELECT 'ok 1 cofre' AS verificacao;

-- 2) Cota: atômica, por dia e por mês.
DO $$ DECLARE r jsonb; BEGIN
  FOR i IN 1..3 LOOP
    r := evo_reservar_requisicoes('a0000000-0000-0000-0000-00000000000a', 1, 3, 1000);
    IF NOT (r->>'ok')::bool THEN RAISE EXCEPTION 'reserva % recusada cedo: %', i, r; END IF;
  END LOOP;
  r := evo_reservar_requisicoes('a0000000-0000-0000-0000-00000000000a', 1, 3, 1000);
  IF (r->>'ok')::bool OR r->>'motivo' <> 'cota_dia' THEN RAISE EXCEPTION 'a 4a reserva devia estourar a cota do dia: %', r; END IF;
  r := evo_reservar_requisicoes('a0000000-0000-0000-0000-00000000000a', 1, NULL, NULL);
  IF NOT (r->>'ok')::bool THEN RAISE EXCEPTION 'sem limite (Pro) devia aceitar'; END IF;
  r := evo_reservar_requisicoes('b0000000-0000-0000-0000-00000000000b', 1, 3, 1000);
  IF (r->>'ok')::bool THEN RAISE EXCEPTION 'escola sem linha não pode reservar'; END IF;
  -- Virada do dia: contador de ontem não conta hoje.
  UPDATE school_evo_sync SET api_calls_day_date = current_date - 2 WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
  r := evo_reservar_requisicoes('a0000000-0000-0000-0000-00000000000a', 1, 3, 1000);
  IF NOT (r->>'ok')::bool OR (r->>'dia')::int <> 1 THEN RAISE EXCEPTION 'contador não virou o dia: %', r; END IF;
END $$;
SELECT 'ok 2 cota' AS verificacao;

-- 3) Regras de plano.
DO $$ BEGIN
  BEGIN
    UPDATE school_evo_sync SET access_mode = 'webhook' WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
    RAISE EXCEPTION 'Plus aceitou webhook';
  EXCEPTION WHEN check_violation THEN NULL; END;
  UPDATE school_evo_sync SET api_plan = 'pro', access_mode = 'webhook' WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
  UPDATE school_evo_sync SET api_plan = 'plus', access_mode = 'polling' WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
  BEGIN
    UPDATE school_evo_sync SET activity_group_ids = '{1,2}', activity_group_names = '{Natação}' WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
    RAISE EXCEPTION 'ids e nomes de grupo descasados foram aceitos';
  EXCEPTION WHEN check_violation THEN NULL; END;
END $$;
SELECT 'ok 3 plano' AS verificacao;

-- 4) Passagem repetida: on_conflict (school_id, entry_key) do nothing; NULL não colide.
INSERT INTO evo_webhook_events (school_id, origin, event_type, status, entry_key) VALUES
  ('a0000000-0000-0000-0000-00000000000a', 'polling', 'entry', 'ignored', 'm5|x|1')
ON CONFLICT (school_id, entry_key) DO NOTHING;
INSERT INTO evo_webhook_events (school_id, origin, event_type, status, entry_key) VALUES
  ('a0000000-0000-0000-0000-00000000000a', 'polling', 'entry', 'ignored', 'm5|x|1')
ON CONFLICT (school_id, entry_key) DO NOTHING;
INSERT INTO evo_webhook_events (school_id, origin, event_type, status) VALUES
  ('a0000000-0000-0000-0000-00000000000a', 'webhook', 'CreateMember', 'ignored'),
  ('a0000000-0000-0000-0000-00000000000a', 'webhook', 'CreateMember', 'ignored');
DO $$ BEGIN
  IF (SELECT count(*) FROM evo_webhook_events) <> 3 THEN RAISE EXCEPTION 'dedup errado: %', (SELECT count(*) FROM evo_webhook_events); END IF;
END $$;
SELECT 'ok 4 dedup' AS verificacao;

-- 5) A RPC da catraca: a chamada da Pacto (sem p_source) continua gravando pacto_turnstile,
--    a da EVO grava evo_turnstile, e origem inventada é recusada.
DO $$ DECLARE r jsonb; BEGIN
  -- terça 2026-10-06, 08:20 (10 min antes da aula das 08:30)
  r := register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                     '2026-10-06', '08:20', '{"hora":"08:20"}');
  IF r->>'situacao' <> 'registrada' THEN RAISE EXCEPTION 'pacto: %', r; END IF;
  IF (SELECT source FROM attendances LIMIT 1) <> 'pacto_turnstile' THEN RAISE EXCEPTION 'default de origem mudou'; END IF;

  DELETE FROM attendances;
  r := register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                     '2026-10-06', '08:20', '{}', 'evo_turnstile');
  IF r->>'situacao' <> 'registrada' THEN RAISE EXCEPTION 'evo: %', r; END IF;
  IF (SELECT source FROM attendances LIMIT 1) <> 'evo_turnstile' THEN RAISE EXCEPTION 'origem evo não gravada'; END IF;

  r := register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                     '2026-10-06', '08:25', '{}', 'evo_turnstile');
  IF r->>'situacao' <> 'ja_marcado' THEN RAISE EXCEPTION 'segunda passagem devia ser ja_marcado: %', r; END IF;

  r := register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                     '2026-10-06', '07:59', '{}', 'evo_turnstile');
  IF r->>'situacao' <> 'fora_da_janela' THEN RAISE EXCEPTION '31 min antes devia ser fora_da_janela: %', r; END IF;

  BEGIN
    PERFORM register_turnstile_attendance('a0000000-0000-0000-0000-00000000000a', '5d000000-0000-0000-0000-0000000005d1',
                                          '2026-10-06', '08:20', '{}', 'manual');
    RAISE EXCEPTION 'origem manual foi aceita pela RPC da catraca';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM NOT LIKE 'origem de catraca inválida%' THEN RAISE; END IF;
  END;

  IF (SELECT count(*) FROM pg_proc WHERE proname = 'register_turnstile_attendance') <> 1
    THEN RAISE EXCEPTION 'sobrou a assinatura antiga da RPC'; END IF;
END $$;
SELECT 'ok 5 catraca' AS verificacao;

-- 6) Privilégios (SEG-15): anon e authenticated não alcançam cofre, cota nem catraca,
--    mesmo com o default privileges concedendo EXECUTE direto.
DO $$
DECLARE f text;
BEGIN
  FOREACH f IN ARRAY ARRAY[
    'evo_set_credential(uuid,text,integer,text,text)',
    'evo_get_credential(uuid)',
    'evo_reservar_requisicoes(uuid,integer,integer,integer)',
    'register_turnstile_attendance(uuid,uuid,date,time,jsonb,text)'] LOOP
    IF has_function_privilege('anon', 'public.' || f, 'execute') OR has_function_privilege('authenticated', 'public.' || f, 'execute')
      THEN RAISE EXCEPTION 'navegador alcança %', f; END IF;
    IF NOT has_function_privilege('service_role', 'public.' || f, 'execute')
      THEN RAISE EXCEPTION 'service_role perdeu %', f; END IF;
  END LOOP;

  IF has_table_privilege('authenticated', 'public.school_evo_sync', 'insert,update,delete')
    THEN RAISE EXCEPTION 'authenticated escreve school_evo_sync'; END IF;
  IF has_table_privilege('authenticated', 'public.evo_webhook_tokens', 'select')
    OR has_table_privilege('authenticated', 'public.evo_webhook_event_payloads', 'select')
    THEN RAISE EXCEPTION 'authenticated lê token ou corpo bruto'; END IF;
  IF has_table_privilege('anon', 'public.school_evo_sync', 'select') OR has_table_privilege('anon', 'public.evo_webhook_events', 'select')
    THEN RAISE EXCEPTION 'anon lê tabela da EVO'; END IF;
END $$;
SELECT 'ok 6 privilegios' AS verificacao;

-- 7) RLS: o professor da escola A vê a linha da A e não a da B; o log é só do admin.
INSERT INTO school_evo_sync (school_id) VALUES ('b0000000-0000-0000-0000-00000000000b');
SET ROLE authenticated;
SET teste.uid = 'e0000000-0000-0000-0000-00000000000e';
DO $$ BEGIN
  IF (SELECT count(*) FROM school_evo_sync) <> 1 THEN RAISE EXCEPTION 'membro vê % linhas de configuração', (SELECT count(*) FROM school_evo_sync); END IF;
  IF (SELECT school_id FROM school_evo_sync) <> 'a0000000-0000-0000-0000-00000000000a' THEN RAISE EXCEPTION 'membro vê outra escola'; END IF;
  IF (SELECT count(*) FROM evo_webhook_events) <> 0 THEN RAISE EXCEPTION 'membro vê o log da catraca'; END IF;
END $$;
SET teste.uid = 'ad000000-0000-0000-0000-0000000000ad';
DO $$ BEGIN
  IF (SELECT count(*) FROM school_evo_sync) <> 2 THEN RAISE EXCEPTION 'admin não vê todas'; END IF;
  IF (SELECT count(*) FROM evo_webhook_events) <> 3 THEN RAISE EXCEPTION 'admin não vê o log'; END IF;
END $$;
RESET ROLE;
SELECT 'ok 7 rls' AS verificacao;
