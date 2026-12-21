-- Custom domains (task 014): a host is either a platform subdomain or the client's own domain, which only serves the
-- client after its DNS is verified. The primary host is the canonical address: the others redirect to it.

alter table tenant_hosts
    add column is_custom   boolean not null default false,
    add column verified_at timestamptz,
    add column is_primary  boolean not null default false;

-- Hosts registered before this migration were created by provisioning and are already serving.
update tenant_hosts set verified_at = created_at;

update tenant_hosts h
set is_primary = true
where h.host = (
    select x.host from tenant_hosts x where x.tenant_id = h.tenant_id order by x.created_at, x.host limit 1);

alter table tenant_hosts
    add constraint ck_tenant_hosts_platform_verified check (is_custom or verified_at is not null),
    add constraint ck_tenant_hosts_primary_verified check (not is_primary or verified_at is not null);

create unique index ux_tenant_hosts_primary on tenant_hosts (tenant_id) where is_primary;
