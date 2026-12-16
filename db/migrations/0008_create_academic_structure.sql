-- Academic structure (tasks 030, 031, 040, 041, 042): audiences, levels and competencies (per tenant), school
-- settings, evaluation periods, class groups with schedules and coordinators, and the holding classes.

-- Audience segments of the tenant (replaces the fixed child/adult of the Azulia).
create table audiences (
    id          uuid primary key,
    tenant_id   uuid not null references tenants(id) on delete cascade,
    name        text not null check (length(name) between 1 and 60),
    order_index integer not null,
    created_at  timestamptz not null,
    updated_at  timestamptz not null,
    unique (tenant_id, id)
);
create unique index ux_audiences_tenant_id_name on audiences (tenant_id, lower(name));

-- Levels are the standard of the tenant network: every school uses the same ladder.
create table levels (
    id          uuid primary key,
    tenant_id   uuid not null references tenants(id) on delete cascade,
    name        text not null check (length(name) between 1 and 80),
    audience_id uuid,
    order_index integer not null,
    is_active   boolean not null default true,
    created_at  timestamptz not null,
    updated_at  timestamptz not null,
    unique (tenant_id, id),
    foreign key (tenant_id, audience_id) references audiences (tenant_id, id)
);
create unique index ux_levels_tenant_id_name on levels (tenant_id, lower(name));
create index ix_levels_tenant_id_order on levels (tenant_id, order_index);

create table competencies (
    id          uuid primary key,
    tenant_id   uuid not null,
    level_id    uuid not null,
    name        text not null check (length(name) between 1 and 200),
    category    text check (length(category) between 1 and 80),
    order_index integer not null,
    unique (tenant_id, id),
    foreign key (tenant_id, level_id) references levels (tenant_id, id) on delete cascade
);
create index ix_competencies_tenant_id_level_id on competencies (tenant_id, level_id, order_index);

-- One row per school. Notification preferences are read by the notification engine (task 110).
create table school_settings (
    tenant_id                          uuid not null,
    school_id                          uuid not null,
    teacher_can_approve_evaluations    boolean not null default false,
    notification_preferences           jsonb not null default '{}' check (jsonb_typeof(notification_preferences) = 'object'),
    updated_at                         timestamptz not null,
    primary key (tenant_id, school_id),
    foreign key (tenant_id, school_id) references schools (tenant_id, id) on delete cascade
);

create table evaluation_periods (
    id         uuid primary key,
    tenant_id  uuid not null,
    school_id  uuid not null,
    name       text not null check (length(name) between 1 and 80),
    start_date date not null,
    end_date   date not null,
    is_active  boolean not null,
    closed_at  timestamptz,
    created_at timestamptz not null,
    check (end_date > start_date),
    unique (tenant_id, id),
    foreign key (tenant_id, school_id) references schools (tenant_id, id) on delete cascade
);
-- At most one active period per school, even with concurrent creations (guide 04 §5).
create unique index ux_evaluation_periods_one_active on evaluation_periods (tenant_id, school_id) where is_active;
create index ix_evaluation_periods_tenant_id_school_id on evaluation_periods (tenant_id, school_id, start_date desc);

create table class_groups (
    id           uuid primary key,
    tenant_id    uuid not null,
    school_id    uuid not null,
    name         text not null check (length(name) between 1 and 120),
    level_id     uuid,
    teacher_id   uuid,
    capacity     integer check (capacity between 1 and 1000),
    location     text check (length(location) between 1 and 60),
    audience_id  uuid,
    is_active    boolean not null default true,
    -- Holding classes (task 042): not in the schedule nor in the occupancy; one of each kind per school.
    holding_kind text check (holding_kind in ('pending_distribution', 'excluded', 'inactive')),
    created_at   timestamptz not null,
    updated_at   timestamptz not null,
    unique (tenant_id, id),
    foreign key (tenant_id, school_id) references schools (tenant_id, id) on delete cascade,
    foreign key (tenant_id, level_id) references levels (tenant_id, id),
    foreign key (tenant_id, audience_id) references audiences (tenant_id, id),
    foreign key (tenant_id, teacher_id) references tenant_members (tenant_id, user_id)
);
create index ix_class_groups_tenant_id_school_id on class_groups (tenant_id, school_id, is_active);
create index ix_class_groups_tenant_id_teacher_id on class_groups (tenant_id, teacher_id);
create unique index ux_class_groups_holding on class_groups (tenant_id, school_id, holding_kind) where holding_kind is not null;

create table class_group_coordinators (
    tenant_id      uuid not null,
    class_group_id uuid not null,
    user_id        uuid not null,
    primary key (tenant_id, class_group_id, user_id),
    foreign key (tenant_id, class_group_id) references class_groups (tenant_id, id) on delete cascade,
    foreign key (tenant_id, user_id) references tenant_members (tenant_id, user_id) on delete cascade
);
create index ix_class_group_coordinators_tenant_id_user_id on class_group_coordinators (tenant_id, user_id);

-- Weekday: 1 = Monday ... 7 = Sunday (ISO 8601), the single convention of the product (guide 04 §5).
-- Times are wall-clock times of the school, never converted with a time zone.
create table class_schedules (
    tenant_id      uuid not null,
    class_group_id uuid not null,
    weekday        smallint not null check (weekday between 1 and 7),
    start_time     time not null,
    end_time       time not null,
    check (end_time > start_time),
    primary key (tenant_id, class_group_id, weekday, start_time),
    foreign key (tenant_id, class_group_id) references class_groups (tenant_id, id) on delete cascade
);

alter table audiences enable row level security;
alter table levels enable row level security;
alter table competencies enable row level security;
alter table school_settings enable row level security;
alter table evaluation_periods enable row level security;
alter table class_groups enable row level security;
alter table class_group_coordinators enable row level security;
alter table class_schedules enable row level security;

-- Existing schools get their holding classes (new ones get them from the application on creation).
insert into class_groups (id, tenant_id, school_id, name, holding_kind, created_at, updated_at)
select gen_random_uuid(), s.tenant_id, s.id, k.name, k.kind, now(), now()
from schools s
cross join (values ('pending_distribution', 'Aguardando distribuição'),
                   ('excluded', 'Excluídos'),
                   ('inactive', 'Inativos')) as k(kind, name)
on conflict do nothing;
