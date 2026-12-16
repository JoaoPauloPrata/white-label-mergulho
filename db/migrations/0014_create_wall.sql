-- Internal wall of each school (task 091): posts with optional image (private storage path), likes and comments.
create table wall_posts (
    id         uuid primary key,
    tenant_id  uuid not null,
    school_id  uuid not null,
    author_id  uuid not null,
    content    text not null check (length(content) between 1 and 4000),
    image_path text check (length(image_path) <= 500),
    created_at timestamptz not null,
    updated_at timestamptz not null,
    unique (tenant_id, id),
    foreign key (tenant_id, school_id) references schools (tenant_id, id) on delete cascade
);
create index ix_wall_posts_tenant_id_school_id on wall_posts (tenant_id, school_id, created_at desc);

create table wall_likes (
    tenant_id  uuid not null,
    post_id    uuid not null,
    user_id    uuid not null,
    created_at timestamptz not null,
    primary key (tenant_id, post_id, user_id),
    foreign key (tenant_id, post_id) references wall_posts (tenant_id, id) on delete cascade
);

create table wall_comments (
    id         uuid primary key,
    tenant_id  uuid not null,
    post_id    uuid not null,
    author_id  uuid not null,
    content    text not null check (length(content) between 1 and 1000),
    created_at timestamptz not null,
    foreign key (tenant_id, post_id) references wall_posts (tenant_id, id) on delete cascade
);
create index ix_wall_comments_tenant_id_post_id on wall_comments (tenant_id, post_id, created_at);

alter table wall_posts enable row level security;
alter table wall_likes enable row level security;
alter table wall_comments enable row level security;
