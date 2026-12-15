import { PageBody, PageHeader } from "@/components/page-header"
import { createServerApiClient } from "@/lib/api/server"
import { requireTenantAdmin } from "@/lib/access"
import { getText } from "@/lib/tenant"
import { accessMessages } from "@/messages/access.pt-BR"
import { messages } from "@/messages/pt-BR"
import { SchoolsManager, type SchoolItem } from "./schools-manager"

export async function generateMetadata() {
  const t = await getText()
  return { title: t(messages.shell.adminItems.schools) }
}

/** Schools of the tenant (task 032): create, edit, pause and resume. Tenant admins only. */
export default async function SchoolsPage() {
  await requireTenantAdmin()
  const [t, schools] = await Promise.all([getText(), createServerApiClient().get<SchoolItem[]>("/api/schools")])
  if (!schools.ok) throw new Error(`Could not load the schools: ${schools.error.code}`)

  return (
    <PageBody>
      <PageHeader title={t(messages.shell.adminItems.schools)} description={t(accessMessages.schools.description)} />
      <SchoolsManager schools={schools.data} />
    </PageBody>
  )
}
