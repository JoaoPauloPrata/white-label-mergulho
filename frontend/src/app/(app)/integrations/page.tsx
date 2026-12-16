import { PageBody, PageHeader } from "@/components/page-header"
import { schoolApi } from "@/lib/access"
import { getText } from "@/lib/tenant"
import { integrationMessages as text } from "@/messages/integrations.pt-BR"
import { IntegrationView, type SchoolIntegration, type Vendor } from "./integration-view"

export async function generateMetadata() {
  return { title: text.title }
}

/** Integration of the active school with its management system (tasks 120, 121). */
export default async function IntegrationsPage() {
  const { api } = await schoolApi("manageIntegrations")
  const [t, vendors, integration] = await Promise.all([
    getText(),
    api.get<Vendor[]>("/api/school/integration/vendors"),
    api.get<SchoolIntegration>("/api/school/integration"),
  ])
  if (!vendors.ok || !integration.ok) throw new Error("Could not load the integration.")

  return (
    <PageBody>
      <PageHeader title={text.title} description={t(text.description)} />
      <IntegrationView vendors={vendors.data} integration={integration.data} />
    </PageBody>
  )
}
