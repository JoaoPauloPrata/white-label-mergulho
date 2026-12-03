\set ON_ERROR_STOP on
-- Dados: duas escolas Next Fit, um admin, um professor da escola A, um aluno.
INSERT INTO schools (id, name, integration_vendor) VALUES
  ('a0000000-0000-0000-0000-00000000000a', 'Escola A', 'nextfit'),
  ('b0000000-0000-0000-0000-00000000000b', 'Escola B', 'nextfit');
INSERT INTO azulia_admins VALUES ('ad000000-0000-0000-0000-0000000000ad');
INSERT INTO school_members (school_id, user_id, role) VALUES ('a0000000-0000-0000-0000-00000000000a', 'e0000000-0000-0000-0000-00000000000e', 'teacher');
INSERT INTO students (id, school_id, full_name, external_id) VALUES
  ('5d000000-0000-0000-0000-0000000005d1', 'a0000000-0000-0000-0000-00000000000a', 'Ana', '500');

-- 1) Cofre: a chave vai ao vault; last4 só alfanumérico; trocar a chave mantém o
--    segredo (sem órfão) e zera o veredito do teste; chave curta é recusada.
SELECT nextfit_set_credential('a0000000-0000-0000-0000-00000000000a', 'nf-chave-1111-1234', 'https://api.nextfit.com.br');
DO $$ BEGIN
  IF (SELECT api_key_last4 FROM school_nextfit_sync WHERE school_id = 'a0000000-0000-0000-0000-00000000000a') <> '1234'
    THEN RAISE EXCEPTION 'last4 errado'; END IF;
  IF nextfit_get_credential('a0000000-0000-0000-0000-00000000000a') <> 'nf-chave-1111-1234'
    THEN RAISE EXCEPTION 'cofre não devolveu a chave'; END IF;
END $$;
UPDATE school_nextfit_sync SET connection_ok = true WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
SELECT nextfit_set_credential('a0000000-0000-0000-0000-00000000000a', 'nf-chave-9999-9999', '');
DO $$ BEGIN
  IF (SELECT count(*) FROM vault.secrets) <> 1 THEN RAISE EXCEPTION 'trocar a chave deixou segredo órfão'; END IF;
  IF (SELECT connection_ok FROM school_nextfit_sync WHERE school_id = 'a0000000-0000-0000-0000-00000000000a') IS NOT NULL
    THEN RAISE EXCEPTION 'trocar a chave não zerou o veredito'; END IF;
  IF (SELECT api_base_url FROM school_nextfit_sync WHERE school_id = 'a0000000-0000-0000-0000-00000000000a') <> 'https://api.nextfit.com.br'
    THEN RAISE EXCEPTION 'endereço vazio não caiu no padrão'; END IF;
  BEGIN
    PERFORM nextfit_set_credential('a0000000-0000-0000-0000-00000000000a', 'curta', 'https://api.nextfit.com.br');
    RAISE EXCEPTION 'chave curta foi aceita';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM NOT LIKE 'Api Key%' THEN RAISE; END IF;
  END;
END $$;
SELECT 'ok 1 cofre' AS verificacao;

-- 2) A chave só vai para a Next Fit: endereço de fora é recusado pelo banco também,
--    e a RPC recusada não deixa segredo no cofre (a transação inteira volta).
DO $$ BEGIN
  BEGIN
    PERFORM nextfit_set_credential('b0000000-0000-0000-0000-00000000000b', 'nf-chave-2222-2222', 'https://atacante.com');
    RAISE EXCEPTION 'endereço de fora foi aceito pela RPC';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    UPDATE school_nextfit_sync SET api_base_url = 'https://api.nextfit.com.br.atacante.com'
     WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
    RAISE EXCEPTION 'sufixo enganoso foi aceito';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    UPDATE school_nextfit_sync SET api_base_url = 'http://api.nextfit.com.br'
     WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
    RAISE EXCEPTION 'http sem s foi aceito';
  EXCEPTION WHEN check_violation THEN NULL; END;
  UPDATE school_nextfit_sync SET api_base_url = 'https://app.nextfit.com.br'
   WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
  IF (SELECT count(*) FROM vault.secrets) <> 1 THEN RAISE EXCEPTION 'RPC recusada deixou segredo no cofre'; END IF;
END $$;
SELECT 'ok 2 endereco' AS verificacao;

-- 3) Regras da configuração, gravadas como a API grava (upsert PARCIAL).
DO $$ BEGIN
  BEGIN
    UPDATE school_nextfit_sync SET contract_base_ids = '{1,2}', contract_base_names = '{Natação}'
     WHERE school_id = 'a0000000-0000-0000-0000-00000000000a';
    RAISE EXCEPTION 'ids e nomes de plano descasados foram aceitos';
  EXCEPTION WHEN check_violation THEN NULL; END;
  INSERT INTO school_nextfit_sync (school_id, contract_base_ids, contract_base_names)
    VALUES ('a0000000-0000-0000-0000-00000000000a', '{60,61}', '{Natação Kids,Natação Bebê}')
    ON CONFLICT (school_id) DO UPDATE SET contract_base_ids = EXCLUDED.contract_base_ids, contract_base_names = EXCLUDED.contract_base_names;
  INSERT INTO school_nextfit_sync (school_id, reconciliation_active)
    VALUES ('a0000000-0000-0000-0000-00000000000a', true)
    ON CONFLICT (school_id) DO UPDATE SET reconciliation_active = EXCLUDED.reconciliation_active;
  INSERT INTO school_nextfit_sync (school_id, age_filter_active, age_filter_max_age)
    VALUES ('a0000000-0000-0000-0000-00000000000a', true, 12)
    ON CONFLICT (school_id) DO UPDATE SET age_filter_active = EXCLUDED.age_filter_active, age_filter_max_age = EXCLUDED.age_filter_max_age;
  INSERT INTO school_nextfit_sync (school_id, deactivation_limit_pct)
    VALUES ('a0000000-0000-0000-0000-00000000000a', 35)
    ON CONFLICT (school_id) DO UPDATE SET deactivation_limit_pct = EXCLUDED.deactivation_limit_pct;
  IF (SELECT secret_id FROM school_nextfit_sync WHERE school_id = 'a0000000-0000-0000-0000-00000000000a') IS NULL
    THEN RAISE EXCEPTION 'upsert parcial apagou a credencial'; END IF;
  BEGIN
    INSERT INTO nextfit_sync_runs (school_id, kind, status) VALUES ('a0000000-0000-0000-0000-00000000000a', 'reconciliation', 'ok');
    RAISE EXCEPTION 'rodada incremental foi aceita — na Next Fit toda rodada é completa';
  EXCEPTION WHEN check_violation THEN NULL; END;
END $$;
SELECT 'ok 3 configuracao' AS verificacao;

-- 4) Privilégios (SEG-15): anon e authenticated não alcançam o cofre nem escrevem.
DO $$
DECLARE f text;
BEGIN
  FOREACH f IN ARRAY ARRAY['nextfit_set_credential(uuid,text,text)', 'nextfit_get_credential(uuid)'] LOOP
    IF has_function_privilege('anon', 'public.' || f, 'execute') OR has_function_privilege('authenticated', 'public.' || f, 'execute')
      THEN RAISE EXCEPTION 'navegador alcança %', f; END IF;
    IF NOT has_function_privilege('service_role', 'public.' || f, 'execute')
      THEN RAISE EXCEPTION 'service_role perdeu %', f; END IF;
  END LOOP;

  IF has_table_privilege('authenticated', 'public.school_nextfit_sync', 'insert,update,delete')
    OR has_table_privilege('authenticated', 'public.nextfit_student_map', 'insert,update,delete')
    OR has_table_privilege('authenticated', 'public.nextfit_sync_runs', 'insert,update,delete')
    THEN RAISE EXCEPTION 'authenticated escreve tabela da Next Fit'; END IF;
  IF has_table_privilege('anon', 'public.school_nextfit_sync', 'select')
    OR has_table_privilege('anon', 'public.nextfit_student_map', 'select')
    OR has_table_privilege('anon', 'public.nextfit_sync_runs', 'select')
    THEN RAISE EXCEPTION 'anon lê tabela da Next Fit'; END IF;
END $$;
SELECT 'ok 4 privilegios' AS verificacao;

-- 5) Mapa pela pessoa + RLS: o professor da escola A vê a configuração e o mapa da
--    A, não a da B; rodadas só o admin.
INSERT INTO nextfit_student_map (school_id, nextfit_client_id, azulia_student_id)
  VALUES ('a0000000-0000-0000-0000-00000000000a', 500, '5d000000-0000-0000-0000-0000000005d1');
DO $$ BEGIN
  BEGIN
    INSERT INTO nextfit_student_map (school_id, nextfit_client_id, azulia_student_id)
      VALUES ('a0000000-0000-0000-0000-00000000000a', 501, '5d000000-0000-0000-0000-0000000005d1');
    RAISE EXCEPTION 'o mesmo aluno ganhou dois clientes';
  EXCEPTION WHEN unique_violation THEN NULL; END;
END $$;
INSERT INTO school_nextfit_sync (school_id) VALUES ('b0000000-0000-0000-0000-00000000000b');
INSERT INTO nextfit_sync_runs (school_id, kind, status) VALUES ('a0000000-0000-0000-0000-00000000000a', 'preview', 'ok');
SET ROLE authenticated;
SET teste.uid = 'e0000000-0000-0000-0000-00000000000e';
DO $$ BEGIN
  IF (SELECT count(*) FROM school_nextfit_sync) <> 1 THEN RAISE EXCEPTION 'membro vê % linhas de configuração', (SELECT count(*) FROM school_nextfit_sync); END IF;
  IF (SELECT school_id FROM school_nextfit_sync) <> 'a0000000-0000-0000-0000-00000000000a' THEN RAISE EXCEPTION 'membro vê outra escola'; END IF;
  IF (SELECT count(*) FROM nextfit_sync_runs) <> 0 THEN RAISE EXCEPTION 'membro vê as rodadas'; END IF;
  IF (SELECT count(*) FROM nextfit_student_map) <> 1 THEN RAISE EXCEPTION 'membro não vê o mapa da própria escola'; END IF;
END $$;
SET teste.uid = 'ad000000-0000-0000-0000-0000000000ad';
DO $$ BEGIN
  IF (SELECT count(*) FROM school_nextfit_sync) <> 2 THEN RAISE EXCEPTION 'admin não vê todas'; END IF;
  IF (SELECT count(*) FROM nextfit_sync_runs) <> 1 THEN RAISE EXCEPTION 'admin não vê as rodadas'; END IF;
END $$;
RESET ROLE;
SELECT 'ok 5 mapa e rls' AS verificacao;
