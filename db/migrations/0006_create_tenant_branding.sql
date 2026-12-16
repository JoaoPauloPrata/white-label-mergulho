-- Brand contract of each tenant (guide 08 §3, tasks 011/013/018). Values are validated by the API domain
-- (TenantBranding); the checks below are the last line. Files live in storage: only their paths are kept.

create table tenant_branding (
    tenant_id          uuid primary key references tenants(id) on delete cascade,
    product_name       text check (length(product_name) between 1 and 60),
    primary_color      text check (primary_color ~ '^#[0-9a-f]{6}$'),
    primary_foreground text check (primary_foreground ~ '^#[0-9a-f]{6}$'),
    accent_color       text check (accent_color ~ '^#[0-9a-f]{6}$'),
    accent_foreground  text check (accent_foreground ~ '^#[0-9a-f]{6}$'),
    radius             text not null default 'medium' check (radius in ('square', 'medium', 'rounded')),
    font               text not null default 'system',
    logo_path          text,
    favicon_path       text,
    login_image_path   text,
    -- {"students": "Tripulantes"}: overrides of the module labels (keys from ModuleKey).
    module_labels      jsonb not null default '{}' check (jsonb_typeof(module_labels) = 'object'),
    -- {"classGroup": {"singular": "grupo", "plural": "grupos", "gender": "masculine"}} (keys from TermKey).
    terms              jsonb not null default '{}' check (jsonb_typeof(terms) = 'object'),
    version            integer not null default 1 check (version > 0),
    updated_at         timestamptz not null,
    check ((primary_color is null) = (primary_foreground is null)),
    check ((accent_color is null) = (accent_foreground is null))
);

alter table tenant_branding enable row level security;

-- Existing tenants start with the default (neutral) brand.
insert into tenant_branding (tenant_id, updated_at)
select id, now() from tenants
on conflict (tenant_id) do nothing;
