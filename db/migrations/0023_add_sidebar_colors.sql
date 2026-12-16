-- Sidebar colors of each tenant. Contrast (text over background, AA) is validated by the API domain
-- (TenantBranding.UpdateSidebar). sidebar_foreground is the color the tenant chose; null means white or black
-- derived from the background.

alter table tenant_branding
    add column sidebar_color      text check (sidebar_color ~ '^#[0-9a-f]{6}$'),
    add column sidebar_foreground text check (sidebar_foreground ~ '^#[0-9a-f]{6}$');
