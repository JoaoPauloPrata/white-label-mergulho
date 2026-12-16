-- Internal notes of the staff about a student (task 046). Never shown outside the school staff.

create table student_notes (
    id         uuid primary key,
    tenant_id  uuid not null,
    student_id uuid not null,
    author_id  uuid not null,
    body       text not null check (length(body) between 1 and 2000),
    created_at timestamptz not null,
    foreign key (tenant_id, student_id) references students (tenant_id, id) on delete cascade
);
create index ix_student_notes_tenant_id_student_id on student_notes (tenant_id, student_id, created_at desc);

alter table student_notes enable row level security;
