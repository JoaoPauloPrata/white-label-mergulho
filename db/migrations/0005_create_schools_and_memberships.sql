-- Schools of a tenant, the user x school x role memberships, tenant admins, platform admins and the
-- user profile. Roles (docs/autorizacao.md):
--   platform admin  platform_admins (no tenant)          every tenant
--   tenant admin    tenant_members.role = 'admin'        every school of one tenant
--   manager / coordinator / teacher / licensee           school_members.role, one school each

-- Operators of the platform itself. Not tied to any tenant.
create table platform_admins (
    user_id    uuid primary key,
    created_at timestamptz not null
);

alter table platform_admins enable row level security;

alter table tenant_members
    add column role text not null default 'member' check (role in ('admin', 'member')),
    add column updated_at timestamptz;

update tenant_members set updated_at = created_at;
alter table tenant_members alter column updated_at set not null;

create table schools (
    id         uuid primary key,
    tenant_id  uuid not null references tenants(id) on delete cascade,
    name       text not null check (length(name) between 1 and 200),
    city       text check (length(city) between 1 and 120),
    state      text check (state ~ '^[A-Z]{2}$'),
    zip_code   text check (zip_code ~ '^[0-9]{8}$'),
    kind       text not null check (kind in ('standard', 'licensed')),
    status     text not null check (status in ('active', 'paused')),
    created_at timestamptz not null,
    updated_at timestamptz not null,
    -- Target of composite foreign keys: a child row can only point to a school of its own tenant.
    unique (tenant_id, id)
);

create unique index ux_schools_tenant_id_name on schools (tenant_id, lower(name));

create table school_members (
    tenant_id        uuid not null,
    school_id        uuid not null,
    user_id          uuid not null,
    role             text not null check (role in ('manager', 'coordinator', 'teacher', 'licensee')),
    sees_all_classes boolean not null default false,
    is_active        boolean not null default true,
    created_at       timestamptz not null,
    updated_at       timestamptz not null,
    primary key (tenant_id, school_id, user_id),
    foreign key (tenant_id, school_id) references schools (tenant_id, id) on delete cascade,
    foreign key (tenant_id, user_id) references tenant_members (tenant_id, user_id) on delete cascade
);

create index ix_school_members_tenant_id_user_id on school_members (tenant_id, user_id);

alter table schools enable row level security;
alter table school_members enable row level security;

-- Personal data of a Supabase Auth user (one per account, shared by every tenant the person belongs to).
-- PII (cpf, phone, birth_date) is returned only to the user and to management roles (SEG-07).
create table profiles (
    user_id              uuid primary key,
    full_name            text not null check (length(full_name) between 1 and 200),
    cpf                  text check (cpf ~ '^[0-9]{11}$'),
    phone                text check (phone ~ '^[0-9]{10,11}$'),
    birth_date           date,
    must_change_password boolean not null default false,
    created_at           timestamptz not null,
    updated_at           timestamptz not null
);

alter table profiles enable row level security;

do $$
begin
    if exists (select from pg_namespace where nspname = 'auth') then
        alter table platform_admins
            add constraint fk_platform_admins_user_id
            foreign key (user_id) references auth.users(id) on delete cascade;
        alter table profiles
            add constraint fk_profiles_user_id
            foreign key (user_id) references auth.users(id) on delete cascade;
    end if;
end
$$;
