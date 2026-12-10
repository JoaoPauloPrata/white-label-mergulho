-- 0001 revoked the default EXECUTE on new public functions from anon/authenticated. On Supabase that
-- made the default ACL explicit ({postgres=X}), which also drops the implicit PUBLIC grant: azulia_api
-- would not be able to call functions created by later migrations. Grant it explicitly.

grant execute on all functions in schema public to azulia_api;

alter default privileges in schema public
    grant execute on functions to azulia_api;
