-- Content of the tenant (tasks 080, 081, 085): library, tools, updates and family content share one model.
-- Files live in private storage (paths only); the API hands out temporary links.

create table content_categories (
    id         uuid primary key,
    tenant_id  uuid not null references tenants(id) on delete cascade,
    section    text not null check (section in ('library', 'tools', 'updates', 'family')),
    name       text not null check (length(name) between 1 and 60),
    created_at timestamptz not null,
    unique (tenant_id, id)
);
create unique index ux_content_categories_name on content_categories (tenant_id, section, lower(name));

create table content_folders (
    id           uuid primary key,
    tenant_id    uuid not null references tenants(id) on delete cascade,
    section      text not null check (section in ('library', 'tools', 'updates', 'family')),
    category_id  uuid,
    title        text not null check (length(title) between 1 and 160),
    description  text check (length(description) <= 2000),
    level_id     uuid,
    audience_id  uuid,
    age_range    text check (length(age_range) <= 40),
    ref_month    smallint check (ref_month between 1 and 12),
    ref_year     smallint check (ref_year between 2000 and 2100),
    is_published boolean not null default false,
    created_at   timestamptz not null,
    updated_at   timestamptz not null,
    unique (tenant_id, id),
    foreign key (tenant_id, category_id) references content_categories (tenant_id, id),
    foreign key (tenant_id, level_id) references levels (tenant_id, id),
    foreign key (tenant_id, audience_id) references audiences (tenant_id, id)
);
create index ix_content_folders_tenant_id_section on content_folders (tenant_id, section, is_published, updated_at desc);

create table content_items (
    id             uuid primary key,
    tenant_id      uuid not null,
    folder_id      uuid not null,
    title          text not null check (length(title) between 1 and 160),
    kind           text not null check (kind in ('video', 'pdf')),
    url            text check (url ~ '^https://' and length(url) <= 1000),
    file_path      text check (length(file_path) <= 500),
    allow_download boolean not null default true,
    order_index    integer not null,
    created_at     timestamptz not null,
    check ((url is null) <> (file_path is null)),
    foreign key (tenant_id, folder_id) references content_folders (tenant_id, id) on delete cascade
);
create index ix_content_items_tenant_id_folder_id on content_items (tenant_id, folder_id, order_index);

alter table content_categories enable row level security;
alter table content_folders enable row level security;
alter table content_items enable row level security;
