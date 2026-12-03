-- Réplica mínima do que a migration da EVO toca no Supabase do Azulia (PG 17).
-- Colunas e constraints copiadas da produção em 2026-10-06 (somente leitura).
-- vault e auth são simulados.

CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE ROLE anon NOLOGIN;
CREATE ROLE authenticated NOLOGIN;
CREATE ROLE service_role NOLOGIN BYPASSRLS;
GRANT USAGE ON SCHEMA public TO anon, authenticated, service_role;

-- Como no Supabase: privilégio padrão concedido DIRETO a anon/authenticated
-- (é a armadilha do SEG-15 que a migration precisa vencer).
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT ALL ON TABLES TO anon, authenticated, service_role;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT EXECUTE ON FUNCTIONS TO anon, authenticated, service_role;

-- auth.uid() a partir de um GUC
CREATE SCHEMA auth;
CREATE FUNCTION auth.uid() RETURNS uuid LANGUAGE sql STABLE AS
$$ SELECT nullif(current_setting('teste.uid', true), '')::uuid $$;
GRANT USAGE ON SCHEMA auth TO anon, authenticated, service_role;
GRANT EXECUTE ON FUNCTION auth.uid() TO anon, authenticated, service_role;

-- vault simulado
CREATE SCHEMA vault;
CREATE TABLE vault.secrets (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), name text UNIQUE, description text, secret text NOT NULL);
CREATE VIEW vault.decrypted_secrets AS SELECT id, name, description, secret AS decrypted_secret FROM vault.secrets;
CREATE FUNCTION vault.create_secret(new_secret text, new_name text, new_description text) RETURNS uuid
LANGUAGE sql AS $$ INSERT INTO vault.secrets(secret, name, description) VALUES (new_secret, new_name, new_description) RETURNING id $$;
CREATE FUNCTION vault.update_secret(secret_id uuid, new_secret text) RETURNS void
LANGUAGE sql AS $$ UPDATE vault.secrets SET secret = new_secret WHERE id = secret_id $$;

CREATE TABLE public.azulia_admins (id uuid PRIMARY KEY, created_at timestamptz DEFAULT now());
CREATE TABLE public.schools (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), organization_id uuid NOT NULL DEFAULT gen_random_uuid(),
  name text NOT NULL, is_active bool DEFAULT true, integration_vendor text NOT NULL DEFAULT 'none');
CREATE TABLE public.school_members (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), school_id uuid NOT NULL REFERENCES schools(id),
  user_id uuid NOT NULL, role text NOT NULL, is_active bool DEFAULT true);
CREATE TABLE public.academic_levels (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), name text NOT NULL DEFAULT 'n', is_adult bool NOT NULL DEFAULT false);
CREATE TABLE public.students (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), school_id uuid NOT NULL REFERENCES schools(id), full_name text NOT NULL,
  is_active bool DEFAULT true, external_id text, inactive_since timestamptz);
CREATE TABLE public.class_groups (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), school_id uuid NOT NULL REFERENCES schools(id),
  academic_level_id uuid NOT NULL REFERENCES academic_levels(id), name text NOT NULL, is_active bool DEFAULT true,
  is_holding_class bool NOT NULL DEFAULT false, holding_kind text, holding_audience text);
CREATE TABLE public.class_schedules (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), class_group_id uuid NOT NULL REFERENCES class_groups(id),
  weekday int NOT NULL CHECK (weekday BETWEEN 1 AND 7), start_time time NOT NULL, end_time time NOT NULL);
CREATE TABLE public.enrollments (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), class_group_id uuid NOT NULL REFERENCES class_groups(id),
  student_id uuid NOT NULL REFERENCES students(id), enrolled_at date DEFAULT CURRENT_DATE, status text DEFAULT 'active',
  UNIQUE (class_group_id, student_id));
CREATE TABLE public.class_sessions (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), class_group_id uuid NOT NULL REFERENCES class_groups(id),
  session_date date NOT NULL, start_time time NOT NULL, status text DEFAULT 'scheduled'
    CHECK (status = ANY (ARRAY['scheduled','in_progress','done','cancelled'])),
  UNIQUE (class_group_id, session_date, start_time));
CREATE TABLE public.attendances (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(), class_session_id uuid NOT NULL REFERENCES class_sessions(id),
  student_id uuid NOT NULL REFERENCES students(id), status text DEFAULT 'present', marked_at timestamptz DEFAULT now(),
  source text NOT NULL DEFAULT 'manual', source_detail jsonb,
  CONSTRAINT attendances_source_check CHECK (source = ANY (ARRAY['manual','pacto_turnstile'])),
  UNIQUE (class_session_id, student_id));

-- Funções de policy, como em produção.
CREATE FUNCTION public.is_azulia_admin() RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER SET search_path TO 'public'
AS $$ SELECT EXISTS (SELECT 1 FROM azulia_admins WHERE id = auth.uid()) $$;
CREATE FUNCTION public.get_my_school_ids() RETURNS uuid[] LANGUAGE sql STABLE SECURITY DEFINER SET search_path TO 'public'
AS $$ SELECT array_agg(sm.school_id) FROM school_members sm JOIN schools s ON s.id = sm.school_id
      WHERE sm.user_id = auth.uid() AND sm.is_active = true AND s.is_active = true AND sm.role <> 'licenciado' $$;

-- A RPC da catraca COMO ESTÁ EM PRODUÇÃO hoje (5 argumentos, origem fixa).
CREATE FUNCTION public.register_turnstile_attendance(p_school_id uuid, p_student_id uuid, p_entrada_date date, p_entrada_time time, p_detail jsonb DEFAULT '{}'::jsonb)
RETURNS jsonb LANGUAGE plpgsql SET search_path TO 'public', 'pg_temp' AS $$
BEGIN
  RETURN jsonb_build_object('situacao', 'versao_antiga');
END $$;
REVOKE ALL ON FUNCTION public.register_turnstile_attendance(uuid, uuid, date, time, jsonb) FROM PUBLIC, anon, authenticated;
GRANT EXECUTE ON FUNCTION public.register_turnstile_attendance(uuid, uuid, date, time, jsonb) TO service_role;
