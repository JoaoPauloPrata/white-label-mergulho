-- Which Supabase Auth users belong to which tenant. A Supabase Auth account is project-wide (one e-mail,
-- one user for every client), so this table is what keeps a user of one tenant out of another.
-- School links and roles (task 020) hang below this membership.

create table tenant_members (
    tenant_id  uuid not null references tenants(id) on delete cascade,
    user_id    uuid not null,
    created_at timestamptz not null,
    primary key (tenant_id, user_id)
);

alter table tenant_members enable row level security;

-- On Supabase, removing the auth user removes the memberships. Guarded: plain Postgres (integration
-- tests) has no auth schema.
do $$
begin
    if exists (select from pg_namespace where nspname = 'auth') then
        alter table tenant_members
            add constraint fk_tenant_members_user_id
            foreign key (user_id) references auth.users(id) on delete cascade;
    end if;
end
$$;
