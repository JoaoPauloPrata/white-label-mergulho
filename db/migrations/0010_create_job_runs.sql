-- Scheduled routines (task 033): one row per execution. Platform-level table (jobs may span tenants).
create table job_runs (
    id          uuid primary key,
    job         text not null check (length(job) between 1 and 100),
    started_at  timestamptz not null,
    finished_at timestamptz,
    status      text not null check (status in ('running', 'succeeded', 'failed', 'skipped')),
    details     text check (length(details) <= 4000)
);

create index ix_job_runs_job_started_at on job_runs (job, started_at desc);

alter table job_runs enable row level security;

-- Students flagged for special attention, per school (task 048): cards and lists look them up.
create index ix_students_special_attention on students (tenant_id, school_id) where special_attention;
