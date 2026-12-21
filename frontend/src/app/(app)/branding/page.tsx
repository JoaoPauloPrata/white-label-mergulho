import { PageBody, PageHeader } from "@/components/page-header"
import { requireTenantAdmin } from "@/lib/access"
import { getCurrentTenant, getText, redirectPlatformOperator } from "@/lib/tenant"
import { messages } from "@/messages/pt-BR"
import { BrandingForm } from "./branding-form"
import { DocumentTemplates } from "./document-templates"

export const metadata = { title: messages.branding.title }

/** Brand, module labels and vocabulary of the tenant (tasks 011, 013, 018). Tenant admins only. */
export default async function BrandingPage() {
  await requireTenantAdmin()
  await redirectPlatformOperator()
  const [t, tenant] = await Promise.all([getText(), getCurrentTenant()])
  if (tenant.status !== "ok") return null

  return (
    <PageBody>
      <PageHeader title={messages.branding.title} description={t(messages.branding.description)} />
      {/* Remounts with fresh values after every save (the version changes). */}
      <BrandingForm key={tenant.tenant.branding.version} branding={tenant.tenant.branding} />
      <DocumentTemplates />
    </PageBody>
  )
}
