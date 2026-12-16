-- Certification track of the staff (tasks 082, 083, 084).
-- Lessons and quiz live in jsonb on the module; the quiz answers never leave the API.

create table certification_modules (
    id               uuid primary key,
    tenant_id        uuid not null references tenants(id) on delete cascade,
    title            text not null check (length(title) between 1 and 160),
    description      text check (length(description) <= 2000),
    workload_minutes integer not null check (workload_minutes between 0 and 100000),
    pass_percent     integer not null check (pass_percent between 1 and 100),
    order_index      integer not null,
    lessons          jsonb not null default '[]',
    quiz             jsonb not null default '[]',
    is_published     boolean not null default false,
    created_at       timestamptz not null,
    updated_at       timestamptz not null,
    unique (tenant_id, id)
);
create index ix_certification_modules_tenant_id on certification_modules (tenant_id, order_index);

create table certification_attempts (
    id            uuid primary key,
    tenant_id     uuid not null,
    module_id     uuid not null,
    user_id       uuid not null,
    score_percent integer not null check (score_percent between 0 and 100),
    passed        boolean not null,
    answers       jsonb not null,
    created_at    timestamptz not null,
    foreign key (tenant_id, module_id) references certification_modules (tenant_id, id) on delete cascade,
    foreign key (tenant_id, user_id) references tenant_members (tenant_id, user_id) on delete cascade
);
create index ix_certification_attempts_tenant_id_user_id on certification_attempts (tenant_id, user_id, module_id);

-- One certificate per member; the code is unique across the platform.
create table certificates (
    id               uuid primary key,
    tenant_id        uuid not null,
    user_id          uuid not null,
    code             text not null unique check (code ~ '^[A-Z0-9]{12}$'),
    full_name        text not null,
    cpf              text not null check (cpf ~ '^[0-9]{11}$'),
    workload_minutes integer not null,
    file_path        text not null,
    issued_at        timestamptz not null,
    unique (tenant_id, user_id),
    foreign key (tenant_id, user_id) references tenant_members (tenant_id, user_id) on delete cascade
);

alter table certification_modules enable row level security;
alter table certification_attempts enable row level security;
alter table certificates enable row level security;
