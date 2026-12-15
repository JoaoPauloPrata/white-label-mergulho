import { redirect } from "next/navigation"
import { PageBody, PageHeader } from "@/components/page-header"
import { getMySchools } from "@/lib/access"
import { createServerApiClient } from "@/lib/api/server"
import { PlatformConsole, type TenantItem } from "./platform-console"

export const metadata = { title: "Clientes da plataforma" }

/** Console of the platform operator (tasks 016, 017): clients, provisioning, suspension. */
export default async function PlatformPage() {
  const mine = await getMySchools()
  if (!mine.isPlatformAdmin) redirect("/access-denied")

  const tenants = await createServerApiClient().get<TenantItem[]>("/api/platform/tenants")
  if (!tenants.ok) throw new Error(`Could not load the tenants: ${tenants.error.code}`)

  return (
    <PageBody>
      <PageHeader title="Clientes da plataforma" description="Todos os clientes, com criação de cliente novo e suspensão." />
      <PlatformConsole tenants={tenants.data} />
    </PageBody>
  )
}
