-- Settings of the tenant (network level) and retention of inactive students (task 052).
-- inactive_student_retention_days null = never delete. The log keeps no personal data (LGPD).

create table tenant_settings (
    tenant_id                       uuid primary key references tenants(id) on delete cascade,
    inactive_student_retention_days integer check (inactive_student_retention_days between 30 and 3650),
    updated_at                      timestamptz not null
);

create table student_deletions (
    id             uuid primary key,
    tenant_id      uuid not null references tenants(id) on delete cascade,
    school_id      uuid not null,
    student_id     uuid not null,
    inactive_since timestamptz not null,
    deleted_at     timestamptz not null
);
create index ix_student_deletions_tenant_id on student_deletions (tenant_id, deleted_at desc);

create index ix_students_inactive_since on students (inactive_since) where not is_active;

alter table tenant_settings enable row level security;
alter table student_deletions enable row level security;
