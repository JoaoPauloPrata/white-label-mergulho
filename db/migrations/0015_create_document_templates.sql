-- PDF templates per tenant (task 019): text blocks per document kind over the product layout. A missing row means
-- the default template of the product.
create table document_templates (
    tenant_id  uuid not null references tenants(id) on delete cascade,
    kind       text not null check (kind in ('evaluation', 'certificate', 'attendance_report', 'report')),
    settings   jsonb not null check (jsonb_typeof(settings) = 'object'),
    updated_at timestamptz not null,
    primary key (tenant_id, kind)
);

alter table document_templates enable row level security;
