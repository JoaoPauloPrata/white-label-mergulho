-- =============================================================================
-- Pacto sync — tabelas de controle da integração com a Pacto Soluções.
--
-- Aplicar manualmente no Supabase externo `dhpqltasfgcbcmrqokra`.
--
-- Notas:
--   • A chave da API da Pacto NUNCA fica em coluna. Fica apenas como Supabase
--     Secret (`PACTO_API_KEY_SANDBOX`) e é lida em `process.env` na server fn.
--   • Todas as escritas nestas tabelas são feitas pela server function
--     `syncPactoStudents` usando o service role — por isso NÃO existem policies
--     de INSERT/UPDATE/DELETE aqui. Só policies de SELECT para leitura no app.
-- =============================================================================

-- 1) school_pacto_sync ---------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.school_pacto_sync (
  school_id                        uuid PRIMARY KEY
                                     REFERENCES public.schools(id) ON DELETE CASCADE,
  empresa_id                       integer NOT NULL,
  dourinho_import_class_group_id   uuid NOT NULL
                                     REFERENCES public.class_groups(id) ON DELETE RESTRICT,
  last_sync_at                     timestamptz,
  last_sync_status                 text,
  last_sync_count                  integer,
  created_at                       timestamptz NOT NULL DEFAULT now()
);

ALTER TABLE public.school_pacto_sync ENABLE ROW LEVEL SECURITY;

-- Leitura: azulia_admins e membros ativos da escola.
DROP POLICY IF EXISTS "school_pacto_sync_select_admin_or_member"
  ON public.school_pacto_sync;
CREATE POLICY "school_pacto_sync_select_admin_or_member"
  ON public.school_pacto_sync
  FOR SELECT
  TO authenticated
  USING (
    EXISTS (SELECT 1 FROM public.azulia_admins a WHERE a.id = auth.uid())
    OR EXISTS (
      SELECT 1 FROM public.school_members m
       WHERE m.school_id = school_pacto_sync.school_id
         AND m.user_id  = auth.uid()
         AND m.is_active = true
    )
  );

-- 2) pacto_student_map --------------------------------------------------------
CREATE TABLE IF NOT EXISTS public.pacto_student_map (
  id                  uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  school_id           uuid NOT NULL
                        REFERENCES public.schools(id) ON DELETE CASCADE,
  pacto_matricula_zw  integer NOT NULL,
  azulia_student_id   uuid NOT NULL
                        REFERENCES public.students(id) ON DELETE CASCADE,
  synced_at           timestamptz NOT NULL DEFAULT now(),
  UNIQUE (school_id, pacto_matricula_zw)
);

CREATE INDEX IF NOT EXISTS pacto_student_map_school_id_idx
  ON public.pacto_student_map (school_id);

ALTER TABLE public.pacto_student_map ENABLE ROW LEVEL SECURITY;

-- Leitura: azulia_admins e membros ativos da escola.
DROP POLICY IF EXISTS "pacto_student_map_select_admin_or_member"
  ON public.pacto_student_map;
CREATE POLICY "pacto_student_map_select_admin_or_member"
  ON public.pacto_student_map
  FOR SELECT
  TO authenticated
  USING (
    EXISTS (SELECT 1 FROM public.azulia_admins a WHERE a.id = auth.uid())
    OR EXISTS (
      SELECT 1 FROM public.school_members m
       WHERE m.school_id = pacto_student_map.school_id
         AND m.user_id  = auth.uid()
         AND m.is_active = true
    )
  );
