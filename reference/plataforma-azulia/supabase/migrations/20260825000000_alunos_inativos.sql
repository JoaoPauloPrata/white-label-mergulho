-- Turma "Inativos" + expiração automática (6 meses) — pedido do dono em 2026-08-25.
--
-- ⚠️ ESTA MIGRATION AINDA NÃO FOI APLICADA em produção (dhpqltasfgcbcmrqokra).
--    Mesma regra das anteriores (20260818000000, 20260824000000): aplicar
--    depende de pedido explícito do dono. Confira
--    `supabase_migrations.schema_migrations` antes (AGENTS.md, seção 1).
--
-- O que muda:
--   1. `class_groups.holding_kind` ganha um terceiro valor, 'inactive' — ao
--      lado de 'pending_distribution' ("Aguardando distribuição") e
--      'excluded' ("Excluídos", que continua existindo e não muda de
--      comportamento: é a remoção manual de um aluno de UMA turma, pelo
--      ícone de lixeira, e não mexe em `students.is_active`).
--   2. Duas turmas novas por escola, "Inativos" e "Inativos (Adultos)" —
--      mesmo padrão de `src/lib/signup.functions.ts` (que agora também as
--      cria para escola nova). Para as 8 escolas já existentes, este script
--      cria as linhas faltantes copiando escola/nível/professor da turma
--      "Excluídos" correspondente.
--   3. `students.inactive_since` — carimbo de quando o aluno virou inativo.
--      É a fonte de verdade da rotina de expiração; a turma "Inativos" é só
--      a vitrine (onde o admin vê e realoca). As duas ficam sincronizadas
--      porque todo caminho que desativa um aluno grava as duas coisas juntas
--      (ficha do aluno, reconciliação diária da Pacto, carga inicial/planilha).
--   4. `public.apagar_alunos_inativos()` — apaga (DELETE, não soft-delete)
--      todo `students` com `is_active=false` e `inactive_since` há mais de 6
--      meses. `students` tem FK ON DELETE CASCADE para `enrollments`,
--      `attendances`, `student_evaluations`, `student_class_history`,
--      `student_level_history`, `session_highlights` e `pacto_student_map` —
--      apagar um aluno apaga todo o histórico dele. É o comportamento pedido
--      ("apaga alunos que estão inativos a mais de 6 meses"), não um archive.
--   5. `pg_cron`, guardado como em FUNC-28/pacto-reconciliacao: só agenda se
--      a extensão estiver habilitada. Ao contrário da reconciliação da Pacto,
--      esta rotina é SQL puro (sem chamada HTTP) — não depende de `pg_net`.

BEGIN;

-- 1) Terceiro valor de holding_kind ------------------------------------------
ALTER TABLE public.class_groups DROP CONSTRAINT IF EXISTS class_groups_holding_kind_check;
ALTER TABLE public.class_groups ADD CONSTRAINT class_groups_holding_kind_check
  CHECK (holding_kind = ANY (ARRAY['pending_distribution', 'excluded', 'inactive']));

-- 2) students.inactive_since --------------------------------------------------
ALTER TABLE public.students ADD COLUMN IF NOT EXISTS inactive_since timestamptz;

-- 3) Turmas "Inativos" para as escolas já existentes, uma por público --------
--    (copia school_id/academic_level_id/teacher_id da turma "Excluídos" da
--    mesma escola/público — mesmo nível, mesmo professor titular provisório).
INSERT INTO public.class_groups
  (school_id, academic_level_id, teacher_id, name, capacity, is_active, is_holding_class, holding_kind, holding_audience)
SELECT
  ex.school_id,
  ex.academic_level_id,
  ex.teacher_id,
  CASE WHEN ex.holding_audience = 'adult' THEN 'Inativos (Adultos)' ELSE 'Inativos' END,
  0,
  true,
  true,
  'inactive',
  ex.holding_audience
FROM public.class_groups ex
WHERE ex.is_holding_class = true
  AND ex.holding_kind = 'excluded'
  AND NOT EXISTS (
    SELECT 1 FROM public.class_groups inv
    WHERE inv.school_id = ex.school_id
      AND inv.is_holding_class = true
      AND inv.holding_kind = 'inactive'
      AND inv.academic_level_id = ex.academic_level_id
  );

-- 4) Rotina de expiração -------------------------------------------------------
CREATE OR REPLACE FUNCTION public.apagar_alunos_inativos()
RETURNS integer
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = public
AS $fn$
DECLARE
  v_count integer;
BEGIN
  DELETE FROM public.students
  WHERE is_active = false
    AND inactive_since IS NOT NULL
    AND inactive_since < now() - interval '6 months';
  GET DIAGNOSTICS v_count = ROW_COUNT;
  IF v_count > 0 THEN
    RAISE NOTICE 'apagar_alunos_inativos: % aluno(s) apagado(s) (inativos ha mais de 6 meses).', v_count;
  END IF;
  RETURN v_count;
END;
$fn$;

COMMENT ON FUNCTION public.apagar_alunos_inativos() IS
  'Chamada pelo job pg_cron "alunos-inativos-expirar-diaria" (00:00). Apaga (DELETE real, cascata) quem esta em students.is_active=false ha mais de 6 meses (inactive_since).';

REVOKE EXECUTE ON FUNCTION public.apagar_alunos_inativos() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.apagar_alunos_inativos() TO service_role;

-- 5) Agendamento — só se pg_cron estiver habilitado (mesmo guard de FUNC-28) --
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_cron') THEN
    PERFORM cron.unschedule('alunos-inativos-expirar-diaria')
      WHERE EXISTS (SELECT 1 FROM cron.job WHERE jobname = 'alunos-inativos-expirar-diaria');

    PERFORM cron.schedule(
      'alunos-inativos-expirar-diaria',
      '0 0 * * *',
      $cron$ SELECT public.apagar_alunos_inativos(); $cron$
    );
  ELSE
    RAISE WARNING 'apagar_alunos_inativos: pg_cron nao habilitado -- job "alunos-inativos-expirar-diaria" nao foi agendado.';
  END IF;
END;
$$;

COMMIT;
