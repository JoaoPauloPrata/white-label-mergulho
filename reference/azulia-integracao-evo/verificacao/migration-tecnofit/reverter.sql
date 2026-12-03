-- REVERTE a migration 20261102000000_tecnofit_integracao_por_academia no Azulia.
-- Só com pedido explícito do dono. Apaga TODOS os dados da integração Tecnofit
-- (configuração, log da catraca, rodadas, vínculos) e as chaves da Tecnofit no cofre.
--
-- A RPC da catraca volta à definição da 20261006000000 (EVO): mesma assinatura,
-- allowlist de origens sem 'tecnofit_turnstile'.

BEGIN;

-- Presenças da catraca Tecnofit impediriam restaurar o CHECK anterior.
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM public.attendances WHERE source = 'tecnofit_turnstile') THEN
    RAISE EXCEPTION 'há presenças com source=tecnofit_turnstile — decida o que fazer com elas antes de reverter';
  END IF;
END $$;

DELETE FROM vault.secrets WHERE id IN (SELECT secret_id FROM public.school_tecnofit_sync WHERE secret_id IS NOT NULL);

DROP FUNCTION IF EXISTS public.tecnofit_get_credential(uuid);
DROP FUNCTION IF EXISTS public.tecnofit_set_credential(uuid, text, text, bigint, text);

DROP TABLE IF EXISTS public.tecnofit_student_map;
ALTER TABLE IF EXISTS public.school_tecnofit_sync DROP CONSTRAINT IF EXISTS school_tecnofit_sync_paused_run_fk;
DROP TABLE IF EXISTS public.tecnofit_sync_runs;
DROP TABLE IF EXISTS public.tecnofit_turnstile_event_payloads;
DROP TABLE IF EXISTS public.tecnofit_turnstile_events;
DROP TABLE IF EXISTS public.school_tecnofit_sync;

ALTER TABLE public.attendances DROP CONSTRAINT IF EXISTS attendances_source_check;
ALTER TABLE public.attendances ADD CONSTRAINT attendances_source_check
  CHECK (source = ANY (ARRAY['manual'::text, 'pacto_turnstile'::text, 'evo_turnstile'::text]));

COMMENT ON COLUMN public.attendances.source IS
  'Quem criou a linha: ''manual'' (alguém na tela), ''pacto_turnstile'' ou ''evo_turnstile'' (catraca). '
  'Não muda quando um humano corrige o status depois.';

CREATE OR REPLACE FUNCTION public.register_turnstile_attendance(
  p_school_id    uuid,
  p_student_id   uuid,
  p_entrada_date date,
  p_entrada_time time,
  p_detail       jsonb DEFAULT '{}'::jsonb,
  p_source       text  DEFAULT 'pacto_turnstile'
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
  -- Allowlist: só origens de catraca. 'manual' por aqui seria mentir a origem.
  IF p_source IS NULL OR p_source NOT IN ('pacto_turnstile', 'evo_turnstile') THEN
    RAISE EXCEPTION 'origem de catraca inválida: %', p_source;
  END IF;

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

  -- A soma `data + time` evita `time '00:15' - interval '30 min'` dar a volta
  -- para 23:45 e nunca casar.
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

  -- `marked_at` fica no DEFAULT. A hora da catraca vai em source_detail->>'hora'.
  INSERT INTO attendances (class_session_id, student_id, status, source, source_detail)
  VALUES (v_session_id, p_student_id, 'present', p_source, p_detail)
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

REVOKE ALL ON FUNCTION public.register_turnstile_attendance(uuid, uuid, date, time, jsonb, text)
  FROM PUBLIC, anon, authenticated;
GRANT EXECUTE ON FUNCTION public.register_turnstile_attendance(uuid, uuid, date, time, jsonb, text)
  TO service_role;

COMMIT;
