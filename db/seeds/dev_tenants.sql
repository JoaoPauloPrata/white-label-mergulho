-- LOCAL DEVELOPMENT ONLY. Never apply to Supabase (it is not a migration).
-- Three tenants on *.localhost hosts (browsers resolve them to 127.0.0.1):
--   http://escola-azul.localhost:3000      active
--   http://escola-coral.localhost:3000     active
--   http://escola-pausada.localhost:3000   suspended

insert into tenants (id, name, slug, status, created_at, updated_at) values
    ('0197f000-0000-7000-8000-00000000000a', 'Escola Azul (dev)',    'escola-azul',    'active',    now(), now()),
    ('0197f000-0000-7000-8000-00000000000b', 'Escola Coral (dev)',   'escola-coral',   'active',    now(), now()),
    ('0197f000-0000-7000-8000-00000000000c', 'Escola Pausada (dev)', 'escola-pausada', 'suspended', now(), now())
on conflict (id) do nothing;

insert into tenant_hosts (host, tenant_id, created_at, verified_at, is_primary) values
    ('escola-azul.localhost',    '0197f000-0000-7000-8000-00000000000a', now(), now(), true),
    ('escola-coral.localhost',   '0197f000-0000-7000-8000-00000000000b', now(), now(), true),
    ('escola-pausada.localhost', '0197f000-0000-7000-8000-00000000000c', now(), now(), true)
on conflict (host) do nothing;
