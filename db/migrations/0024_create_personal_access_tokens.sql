-- Personal access tokens (task 151): let an assistant (MCP client) act as the user on one tenant. Only the SHA-256
-- of the token is stored; the plain value is shown once. The token carries no permission of its own: every request
-- is checked like the user's session (membership, role, school).

create table personal_access_tokens (
    id           uuid primary key,
    tenant_id    uuid not null references tenants(id) on delete cascade,
    user_id      uuid not null,
    name         text not null check (length(name) between 1 and 60),
    token_hash   text not null unique check (token_hash ~ '^[0-9a-f]{64}$'),
    hint         text not null check (length(hint) = 4),
    created_at   timestamptz not null,
    expires_at   timestamptz not null check (expires_at > created_at),
    last_used_at timestamptz,
    revoked_at   timestamptz
);

create index personal_access_tokens_tenant_user_idx on personal_access_tokens (tenant_id, user_id, created_at desc);

alter table personal_access_tokens enable row level security;

-- On Supabase, removing the auth user removes the tokens. Guarded: plain Postgres (integration tests) has no auth
-- schema.
do $$
begin
    if exists (select from pg_namespace where nspname = 'auth') then
        alter table personal_access_tokens
            add constraint fk_personal_access_tokens_user_id
            foreign key (user_id) references auth.users(id) on delete cascade;
    end if;
end
$$;
