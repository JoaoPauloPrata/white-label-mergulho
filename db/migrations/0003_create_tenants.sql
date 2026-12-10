-- White-label clients and the hosts that resolve to each one (platform subdomain or own domain).
-- The tenant registry is platform-level: it has no tenant_id of its own.

create table tenants (
    id         uuid primary key,
    name       text not null check (length(name) between 1 and 200),
    slug       text not null unique check (slug ~ '^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$'),
    status     text not null check (status in ('active', 'suspended')),
    created_at timestamptz not null,
    updated_at timestamptz not null
);

-- A host belongs to exactly one tenant. Stored canonical: lowercase, no port, no trailing dot.
create table tenant_hosts (
    host       text primary key check (host = lower(host) and length(host) between 1 and 253),
    tenant_id  uuid not null references tenants(id) on delete cascade,
    created_at timestamptz not null
);

create index ix_tenant_hosts_tenant_id on tenant_hosts (tenant_id);

alter table tenants enable row level security;
alter table tenant_hosts enable row level security;
