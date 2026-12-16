-- Students and enrollments (tasks 043, 044). Enrollment rows are also the class history of the student
-- (started_at / ended_at): moving a student ends one enrollment and starts another in the same transaction.

create table students (
    id                uuid primary key,
    tenant_id         uuid not null,
    school_id         uuid not null,
    full_name         text not null check (length(full_name) between 1 and 200),
    birth_date        date,
    gender            text check (gender in ('female', 'male', 'other')),
    level_id          uuid,
    guardian_name     text not null check (length(guardian_name) between 1 and 200),
    guardian_phone    text check (guardian_phone ~ '^[0-9]{10,11}$'),
    guardian_email    text check (guardian_email = lower(guardian_email) and length(guardian_email) between 3 and 320),
    special_attention boolean not null default false,
    external_id       text check (length(external_id) between 1 and 120),
    is_active         boolean not null default true,
    inactive_since    timestamptz,
    created_at        timestamptz not null,
    updated_at        timestamptz not null,
    check (is_active = (inactive_since is null)),
    unique (tenant_id, id),
    foreign key (tenant_id, school_id) references schools (tenant_id, id) on delete cascade,
    foreign key (tenant_id, level_id) references levels (tenant_id, id)
);
create index ix_students_tenant_id_school_id_name on students (tenant_id, school_id, lower(full_name));
create unique index ux_students_tenant_id_school_id_external_id on students (tenant_id, school_id, external_id)
    where external_id is not null;

create table enrollments (
    id             uuid primary key,
    tenant_id      uuid not null,
    school_id      uuid not null,
    student_id     uuid not null,
    class_group_id uuid not null,
    status         text not null check (status in ('active', 'ended')),
    started_at     timestamptz not null,
    ended_at       timestamptz,
    renewal_date   date,
    check ((status = 'active') = (ended_at is null)),
    unique (tenant_id, id),
    foreign key (tenant_id, student_id) references students (tenant_id, id) on delete cascade,
    foreign key (tenant_id, class_group_id) references class_groups (tenant_id, id) on delete cascade
);
-- No duplicate active enrollment in the same class; past enrollments stay as history (guide 04 §2.3).
create unique index ux_enrollments_active on enrollments (tenant_id, class_group_id, student_id) where status = 'active';
create index ix_enrollments_tenant_id_student_id on enrollments (tenant_id, student_id, started_at desc);
create index ix_enrollments_tenant_id_class_group_id on enrollments (tenant_id, class_group_id) where status = 'active';

alter table students enable row level security;
alter table enrollments enable row level security;
