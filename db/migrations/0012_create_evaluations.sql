-- Pedagogical evaluation (tasks 070–073). The scoring model is configurable per tenant (default: the Azulia model) and
-- each evaluation keeps a copy of the model it was scored with, so changing the model never rewrites old results.

create table evaluation_models (
    tenant_id  uuid primary key references tenants(id) on delete cascade,
    model      jsonb not null check (jsonb_typeof(model) = 'object'),
    updated_at timestamptz not null
);

create table evaluations (
    id                 uuid primary key,
    tenant_id          uuid not null,
    school_id          uuid not null,
    period_id          uuid not null,
    student_id         uuid not null,
    level_id           uuid,
    class_group_id     uuid,
    evaluator_id       uuid not null,
    status             text not null check (status in ('draft', 'submitted', 'approved', 'rejected', 'completed')),
    -- {"competencies":[{"competencyId","name","grade","points"}],"attitudes":[{"name","option","points"}],...}
    scores             jsonb not null check (jsonb_typeof(scores) = 'object'),
    model              jsonb not null check (jsonb_typeof(model) = 'object'),
    lessons            integer not null check (lessons >= 0),
    attended           integer not null check (attended between 0 and lessons),
    -- 0 is valid: a class without recorded lessons (guide 04 §5).
    attendance_points  integer not null check (attendance_points >= 0),
    total_points       integer not null check (total_points >= 0),
    max_points         integer not null check (max_points >= 0),
    percent            integer not null check (percent between 0 and 100),
    phase              smallint not null check (phase >= 1),
    notes              text check (length(notes) <= 4000),
    reviewer_id        uuid,
    reviewer_notes     text check (length(reviewer_notes) <= 2000),
    reviewed_at        timestamptz,
    pending_promotion  boolean not null default false,
    submitted_at       timestamptz,
    created_at         timestamptz not null,
    updated_at         timestamptz not null,
    unique (tenant_id, id),
    -- One evaluation per student per period (gap of the Azulia, guide 04 §5).
    unique (tenant_id, period_id, student_id),
    foreign key (tenant_id, school_id) references schools (tenant_id, id) on delete cascade,
    foreign key (tenant_id, period_id) references evaluation_periods (tenant_id, id),
    foreign key (tenant_id, student_id) references students (tenant_id, id) on delete cascade,
    foreign key (tenant_id, level_id) references levels (tenant_id, id)
);
create index ix_evaluations_tenant_id_school_id_status on evaluations (tenant_id, school_id, status);
create index ix_evaluations_tenant_id_student_id on evaluations (tenant_id, student_id, created_at desc);

-- Level changes of a student (task 073).
create table student_level_history (
    id            uuid primary key,
    tenant_id     uuid not null,
    student_id    uuid not null,
    from_level_id uuid,
    to_level_id   uuid,
    evaluation_id uuid,
    changed_by    uuid not null,
    changed_at    timestamptz not null,
    foreign key (tenant_id, student_id) references students (tenant_id, id) on delete cascade
);
create index ix_student_level_history_tenant_id_student_id on student_level_history (tenant_id, student_id, changed_at desc);

alter table evaluation_models enable row level security;
alter table evaluations enable row level security;
alter table student_level_history enable row level security;
