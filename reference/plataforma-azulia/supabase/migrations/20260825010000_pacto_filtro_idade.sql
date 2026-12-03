-- Filtro de idade máxima da integração Pacto (pedido do dono, 2026-08-25).
--
-- ⚠️ Migration ainda não aplicada em produção — aplicar pelo SQL Editor ou MCP,
--    a pedido explícito do dono, item a item (AGENTS.md do workspace, regra 2).
--
-- Cada academia pode ligar um teto de idade opcional para a integração Pacto.
-- Afeta só matrícula NOVA — tanto na carga inicial ("Trazer alunos da Pacto")
-- quanto na reconciliação diária (`reconcilePactoImport` e o espelho em
-- `supabase/functions/pacto-reconciliacao/index.ts`). Aluno já existente no
-- Azulia nunca é desativado por causa deste filtro — só o gate de "matrícula
-- nova" (mesmo espírito do filtro de modalidade, `skipAudienceGate`) o usa.
--
-- Desligado (`age_filter_active = false`), não há limite — `age_filter_max_age`
-- fica nulo. Ligado, a idade é obrigatória (0 a 120 anos).
ALTER TABLE public.school_pacto_sync
  ADD COLUMN IF NOT EXISTS age_filter_active boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS age_filter_max_age integer;

ALTER TABLE public.school_pacto_sync
  DROP CONSTRAINT IF EXISTS school_pacto_sync_age_filter_check;
ALTER TABLE public.school_pacto_sync
  ADD CONSTRAINT school_pacto_sync_age_filter_check
  CHECK (
    (age_filter_active = false AND age_filter_max_age IS NULL)
    OR (age_filter_active = true AND age_filter_max_age BETWEEN 0 AND 120)
  );

COMMENT ON COLUMN public.school_pacto_sync.age_filter_max_age IS
  'Idade máxima (anos, calculada a partir de birth_date) para matrícula NOVA trazida da Pacto — carga inicial e reconciliação diária. Nunca desativa aluno já existente no Azulia. Nulo quando o filtro está desligado.';

-- Nenhuma policy nova: `school_pacto_sync` já não tem INSERT/UPDATE para
-- authenticated (SEG-14) — a escrita passa pela server function
-- `salvarFiltroIdadePacto`, com service role, igual às demais colunas desta
-- tabela.
