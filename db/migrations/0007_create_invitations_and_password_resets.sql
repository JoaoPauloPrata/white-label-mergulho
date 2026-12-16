-- Invitations (task 022) and manager-issued password reset codes (task 023).
-- Codes are secrets (guide 06 R1): only a SHA-256 hash is stored; the code is shown once when issued.

create table invitations (
    id                uuid primary key,
    tenant_id         uuid not null references tenants(id) on delete cascade,
    email             text not null check (email = lower(email) and length(email) between 3 and 320),
    full_name         text not null check (length(full_name) between 1 and 200),
    role              text not null check (role in ('manager', 'coordinator', 'teacher', 'licensee')),
    code_hash         text not null,
    status            text not null check (status in ('pending', 'completed', 'cancelled')),
    expires_at        timestamptz not null,
    invited_by        uuid not null,
    completed_user_id uuid,
    created_at        timestamptz not null,
    updated_at        timestamptz not null,
    unique (tenant_id, id)
);

-- One open invitation per e-mail per tenant.
create unique index ux_invitations_tenant_id_email_pending on invitations (tenant_id, email) where status = 'pending';
create index ix_invitations_tenant_id_status on invitations (tenant_id, status, created_at desc);

create table invitation_schools (
    tenant_id     uuid not null,
    invitation_id uuid not null,
    school_id     uuid not null,
    primary key (tenant_id, invitation_id, school_id),
    foreign key (tenant_id, invitation_id) references invitations (tenant_id, id) on delete cascade,
    foreign key (tenant_id, school_id) references schools (tenant_id, id) on delete cascade
);

create table password_reset_codes (
    id         uuid primary key,
    tenant_id  uuid not null references tenants(id) on delete cascade,
    user_id    uuid not null,
    code_hash  text not null,
    expires_at timestamptz not null,
    used_at    timestamptz,
    created_by uuid not null,
    created_at timestamptz not null,
    foreign key (tenant_id, user_id) references tenant_members (tenant_id, user_id) on delete cascade
);

create index ix_password_reset_codes_tenant_id_user_id on password_reset_codes (tenant_id, user_id, created_at desc);

alter table invitations enable row level security;
alter table invitation_schools enable row level security;
alter table password_reset_codes enable row level security;

-- E-mail of the account, copied when the invitation is completed: finds the account on a password reset
-- without reading the auth schema (the API role has no access to it).
alter table profiles add column email text check (email = lower(email) and length(email) between 3 and 320);
create unique index ux_profiles_email on profiles (email);
