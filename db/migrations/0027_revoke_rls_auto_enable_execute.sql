-- Supabase creates public.rls_auto_enable() (event trigger function behind the "enable RLS automatically" setting) with
-- EXECUTE for PUBLIC, anon and authenticated, which the security advisor flags (SECURITY DEFINER callable through
-- /rest/v1/rpc). Event trigger functions are never called by role: Postgres does not check EXECUTE when the trigger
-- fires, so revoking keeps the trigger working. Guarded: the function exists only on Supabase, not in local Postgres.
do $$
begin
    if exists (select 1 from pg_proc p join pg_namespace n on n.oid = p.pronamespace
               where n.nspname = 'public' and p.proname = 'rls_auto_enable') then
        revoke execute on function public.rls_auto_enable() from public, anon, authenticated, azulia_api;
    end if;
end
$$;
