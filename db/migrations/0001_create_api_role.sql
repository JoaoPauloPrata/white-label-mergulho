-- Database role used by the .NET API (never service_role).
-- The password is NOT set here: it is a secret and lives outside the repository.
-- After applying, set it once in the Supabase SQL editor:
--   alter role azulia_api with password '<secret>';
-- and use it in ConnectionStrings__Database (pooler user: azulia_api.<project_ref>).

do $$
begin
    if not exists (select from pg_roles where rolname = 'azulia_api') then
        -- BYPASSRLS: RLS stays enabled on every table only to shut the Supabase Data API
        -- (anon/authenticated). Tenant isolation is enforced by the API's SQL (where tenant_id = @TenantId).
        create role azulia_api with login noinherit bypassrls nocreatedb nocreaterole;
    end if;
end
$$;

-- Bounded sessions: a stuck request must not hold locks forever.
alter role azulia_api set statement_timeout = '30s';
alter role azulia_api set idle_in_transaction_session_timeout = '60s';

-- Data only: read and write rows. No DDL, no TRUNCATE, no ownership.
grant usage on schema public to azulia_api;
grant select, insert, update, delete on all tables in schema public to azulia_api;
grant usage, select on all sequences in schema public to azulia_api;

-- Tables created later by the migration owner get the same grants automatically.
alter default privileges in schema public
    grant select, insert, update, delete on tables to azulia_api;
alter default privileges in schema public
    grant usage, select on sequences to azulia_api;

-- Supabase grants every new public table to anon/authenticated by default (Data API).
-- Revoke that default so nothing is exposed even if a table ever misses RLS.
-- Guarded: plain Postgres (integration tests) has no such roles.
do $$
begin
    if exists (select from pg_roles where rolname = 'anon') then
        alter default privileges in schema public revoke all on tables from anon, authenticated;
        alter default privileges in schema public revoke all on sequences from anon, authenticated;
        alter default privileges in schema public revoke all on functions from anon, authenticated;
    end if;
end
$$;
