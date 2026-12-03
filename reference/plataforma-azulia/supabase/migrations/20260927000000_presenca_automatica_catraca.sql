-- -----------------------------------------------------------------------------
-- Presença automática pela catraca da Pacto (evento `operacao: "ACESSO"`).
--
-- A Pacto dispara um webhook em tempo real a cada passagem de aluno na catraca.
-- Quando a academia liga a presença automática, essa passagem vira presença na
-- aula que o aluno tem naquele horário — sem ninguém abrir a chamada.
--
-- Três peças aqui:
--   1. `attendances.source` / `source_detail` — de onde veio cada marcação.
--   2. `school_pacto_sync.auto_attendance_active` — o liga/desliga por academia.
--   3. `register_turnstile_attendance()` — casa a passagem com a aula e grava,
--      numa transação só.
--
-- SOBRE OS GRANTS ABAIXO — conferido no banco em 2026-09-27
-- `attendances` e `school_pacto_sync` têm GRANT **no nível da tabela** para
-- `anon`/`authenticated`, então coluna nova já nasce acessível: os `GRANT
-- SELECT (coluna)` abaixo são redundantes. Ficam de propósito, como rede para
-- o dia em que alguma dessas tabelas for convertida para grant por coluna.
--
-- A armadilha 2.2 do AGENTS.md (coluna nova nasce sem privilégio) vale só para
-- as tabelas que REALMENTE têm grant por coluna, isto é, aquelas sem
-- SELECT/INSERT/UPDATE de tabela: `school_members`, `school_settings` e
-- `certification_quiz_options`. Confira antes de assumir:
--   select table_name, privilege_type from information_schema.table_privileges
--    where table_schema='public' and grantee='authenticated' and table_name=…;
--
-- ⚠️ CONSEQUÊNCIA: `authenticated` TEM INSERT/UPDATE em `attendances.source`,
-- porque herda do grant de tabela. Um membro da academia pode, via API, gravar
-- presença com `source='pacto_turnstile'` como se tivesse vindo da catraca.
-- Isso NÃO é escalada de privilégio — a policy `attendances_manage` já o
-- autoriza a criar e alterar qualquer presença da escola dele; o que ele ganha
-- é mentir sobre a ORIGEM de algo que já podia criar. O código da tela nunca
-- envia `source`, então na prática a coluna é escrita só pelo DEFAULT 'manual'
-- e pela RPC. Se um dia o selo precisar ser à prova de adulteração, o caminho é
-- um trigger que recuse `pacto_turnstile` fora de `service_role` — não mexer no
-- grant de tabela, que quebraria a chamada inteira.
--
-- O que preserva o selo "chegou às 08:12" é outra coisa: o `upsert` da chamada
-- manual não menciona `source`/`source_detail`, e o PostgREST só atualiza as
-- colunas presentes no corpo. A linha da catraca sobrevive à confirmação do
-- professor.
--
-- ⚠️ FUSO HORÁRIO: não existe conversão em nenhum ponto deste caminho.
-- A Pacto manda a hora local da academia sem timezone ("16/09/2026 07:45:12"),
-- `class_schedules.start_time` é `time without time zone` (hora de parede) e a
-- comparação abaixo é hora de parede contra hora de parede. Converter para UTC
-- em qualquer ponto deslocaria a aula em 3 horas. A hora da passagem vai para
-- `source_detail->>'hora'` como texto, justamente para não passar por `timestamptz`.
-- -----------------------------------------------------------------------------

-- ─────────────────────────── 1. Origem da marcação ───────────────────────────

ALTER TABLE public.attendances
  ADD COLUMN IF NOT EXISTS source text NOT NULL DEFAULT 'manual';

ALTER TABLE public.attendances
  ADD COLUMN IF NOT EXISTS source_detail jsonb;

DO $$
BEGIN
  IF NOT EXISTS (
    SELECT 1 FROM pg_constraint WHERE conname = 'attendances_source_check'
  ) THEN
    ALTER TABLE public.attendances
      ADD CONSTRAINT attendances_source_check
      CHECK (source IN ('manual', 'pacto_turnstile'));
  END IF;
END $$;

COMMENT ON COLUMN public.attendances.source IS
  'Quem criou a linha: ''manual'' (alguém na tela) ou ''pacto_turnstile'' (catraca). '
  'Não muda quando um humano corrige o status depois — a correção fica no status, '
  'e a passagem original continua registrada em pacto_webhook_events.';

COMMENT ON COLUMN public.attendances.source_detail IS
  'Contexto da passagem, só para linhas da catraca: '
  '{"hora":"07:45","coletor":"Catraca Entrada Principal","meio":"Biometria"}. '
  '`hora` é hora de parede da academia, texto — nunca timestamptz (ver cabeçalho).';

-- O navegador lê as duas para desenhar o selo e a faixa de aviso (já podia:
-- ver a nota sobre grants no cabeçalho).
GRANT SELECT (source, source_detail) ON public.attendances TO anon, authenticated;

-- ────────────────────── 2. Liga/desliga por academia ─────────────────────────

ALTER TABLE public.school_pacto_sync
  ADD COLUMN IF NOT EXISTS auto_attendance_active boolean NOT NULL DEFAULT false;

COMMENT ON COLUMN public.school_pacto_sync.auto_attendance_active IS
  'Presença automática pela catraca. Nasce desligada: ligar é decisão da academia, '
  'e depende de o webhook estar ativo e de as turmas terem horário em class_schedules.';

-- A tela de chamada (professor/coordenador, não só admin) lê esta coluna para
-- decidir se mostra a faixa de aviso. Quem libera a LINHA é a policy
-- `school_pacto_sync_select_admin_or_member`; o privilégio da coluna já vem do
-- grant de tabela (ver cabeçalho) — este GRANT é a rede, não o que faz funcionar.
GRANT SELECT (auto_attendance_active) ON public.school_pacto_sync TO anon, authenticated;

-- ───────────────── 3. Casar a passagem com a aula e gravar ───────────────────
--
-- Por que RPC e não três chamadas do edge function: duas passagens quase
-- simultâneas na mesma turma criariam a mesma `class_sessions` em corrida
-- (UNIQUE turma+data+hora). Aqui sessão e presença entram juntas, como manda a
-- seção 3 do AGENTS.md.
--
-- Regras de negócio, decididas pelo dono em 2026-09-27:
--
--   • JANELA — a passagem vale de 30 minutos antes do início até o fim da aula.
--     O trecho antes do início é o que pega quem chega adiantado; o resto pega
--     quem chega atrasado.
--
--   • DESEMPATE — entre aulas cuja janela contém a passagem, ganha a de início
--     mais próximo. Quem chega 40 minutos depois do início de uma aula de 45
--     está chegando para a seguinte, não para o fim daquela. Em 2026-09-27
--     nenhum aluno em produção está em duas turmas, então o desempate ainda não
--     é exercido — existem duas turmas chamadas "Infantil 1" com aulas coladas
--     na terça (08:30–09:15 e 09:15–10:00), mas são grupos distintos, com
--     alunos distintos. O desempate passa a valer no dia em que um aluno for
--     matriculado em duas turmas com janelas que se sobrepõem.
--
--   • HUMANO SEMPRE VENCE — `ON CONFLICT DO NOTHING` na presença. Se já existe
--     linha para aquele aluno naquela sessão, seja de um professor ou de uma
--     passagem anterior, a catraca não reescreve. A passagem ignorada continua
--     visível em `pacto_webhook_events`.
--
--   • SÓ OS PRESENTES — ninguém é marcado ausente por automação. A sessão fica
--     parcial até um humano fechar a chamada. O relatório de frequência agrega
--     por aluno sobre as linhas que existem, então sessão parcial não derruba
--     o percentual de quem não passou: ele simplesmente não conta ainda.
--
-- Os `situacao` de recusa são propositalmente específicos — são eles que o
-- suporte lê no log de eventos para saber por que a presença não saiu. Hoje
-- 812 das 834 matrículas estão em turma de espera e só 6 turmas têm horário,
-- então "sem_turma" e "turma_sem_aula" vão ser a maioria dos eventos.

CREATE OR REPLACE FUNCTION public.register_turnstile_attendance(
  p_school_id    uuid,
  p_student_id   uuid,
  p_entrada_date date,
  p_entrada_time time,
  p_detail       jsonb DEFAULT '{}'::jsonb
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
  -- Turma real (não a de espera) em que o aluno está matriculado nesta academia.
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

  -- Alguma dessas turmas tem aula no dia da semana da passagem?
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

  -- A aula cuja janela contém a passagem, desempatada pelo início mais próximo.
  -- A soma `data + time` evita o problema de `time '00:15' - interval '30 min'`
  -- dar a volta para 23:45 e nunca casar.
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

  -- `marked_at` fica no DEFAULT (now() = quando processamos). A hora da catraca
  -- vai em `source_detail->>'hora'` como texto: ver a nota de fuso no cabeçalho.
  INSERT INTO attendances (class_session_id, student_id, status, source, source_detail)
  VALUES (v_session_id, p_student_id, 'present', 'pacto_turnstile', p_detail)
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

-- Esta função escreve presença sem passar por RLS de quem chamou. Só o edge
-- function (service_role) pode chamá-la: um membro da academia que a
-- alcançasse poderia forjar presença de catraca para qualquer aluno.
-- (Isto NÃO contraria a armadilha 2.1 — aquela vale para as cinco funções
-- usadas dentro de policy, e esta não é usada em policy nenhuma.)
REVOKE ALL ON FUNCTION public.register_turnstile_attendance(uuid, uuid, date, time, jsonb)
  FROM PUBLIC, anon, authenticated;
GRANT EXECUTE ON FUNCTION public.register_turnstile_attendance(uuid, uuid, date, time, jsonb)
  TO service_role;

-- A casagem do aluno no webhook entra por (school_id, pacto_codigo_cliente) —
-- já coberto por `pacto_student_map_school_codigo_cliente_key` — e pela
-- matrícula, coberta por `pacto_student_map_school_id_pacto_matricula_zw_key`.
-- O fallback final é `students.external_id`, que não tem índice:
CREATE INDEX IF NOT EXISTS students_school_external_id_idx
  ON public.students (school_id, external_id)
  WHERE external_id IS NOT NULL;
