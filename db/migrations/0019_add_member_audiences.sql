-- Audiences a member serves in the school (task 090), e.g. children and adults. Informative.

create table school_member_audiences (
    tenant_id   uuid not null,
    school_id   uuid not null,
    user_id     uuid not null,
    audience_id uuid not null,
    primary key (tenant_id, school_id, user_id, audience_id),
    foreign key (tenant_id, school_id, user_id) references school_members (tenant_id, school_id, user_id) on delete cascade,
    foreign key (tenant_id, audience_id) references audiences (tenant_id, id) on delete cascade
);

alter table school_member_audiences enable row level security;
