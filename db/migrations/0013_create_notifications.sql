-- In-app notifications (task 110). Written only by the server (guide 06 R3): there is no API to create one.
create table notifications (
    id         uuid primary key,
    tenant_id  uuid not null references tenants(id) on delete cascade,
    school_id  uuid,
    user_id    uuid not null,
    type       text not null check (length(type) between 1 and 60),
    data       jsonb not null default '{}' check (jsonb_typeof(data) = 'object'),
    -- Same alert once a day per recipient (task 111): automatic alerts fill it, events leave it null.
    dedup_key  text check (length(dedup_key) <= 200),
    read_at    timestamptz,
    created_at timestamptz not null,
    foreign key (tenant_id, school_id) references schools (tenant_id, id) on delete cascade
);

create index ix_notifications_tenant_id_user_id on notifications (tenant_id, user_id, created_at desc);
create index ix_notifications_unread on notifications (tenant_id, user_id) where read_at is null;
create unique index ux_notifications_dedup on notifications (tenant_id, user_id, dedup_key) where dedup_key is not null;

alter table notifications enable row level security;
