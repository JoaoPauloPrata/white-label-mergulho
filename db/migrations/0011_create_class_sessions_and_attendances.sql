-- Attendance (task 061). A session is one lesson of a class on a date and start time; taking the attendance again for
-- the same lesson updates it (unique key) instead of creating another one (guide 04 §5).

create table class_sessions (
    id             uuid primary key,
    tenant_id      uuid not null,
    school_id      uuid not null,
    class_group_id uuid not null,
    session_date   date not null,
    start_time     time not null,
    taken_by       uuid,
    taken_at       timestamptz not null,
    unique (tenant_id, id),
    unique (tenant_id, class_group_id, session_date, start_time),
    foreign key (tenant_id, class_group_id) references class_groups (tenant_id, id) on delete cascade
);
create index ix_class_sessions_tenant_id_school_id_date on class_sessions (tenant_id, school_id, session_date);

-- source: 'manual' (attendance taken in the app) or 'turnstile' (task 126). Always set by the server.
create table attendances (
    tenant_id   uuid not null,
    session_id  uuid not null,
    student_id  uuid not null,
    status      text not null check (status in ('present', 'absent')),
    source      text not null check (source in ('manual', 'turnstile')),
    recorded_at timestamptz not null,
    primary key (tenant_id, session_id, student_id),
    foreign key (tenant_id, session_id) references class_sessions (tenant_id, id) on delete cascade,
    foreign key (tenant_id, student_id) references students (tenant_id, id) on delete cascade
);
create index ix_attendances_tenant_id_student_id on attendances (tenant_id, student_id);

alter table class_sessions enable row level security;
alter table attendances enable row level security;
