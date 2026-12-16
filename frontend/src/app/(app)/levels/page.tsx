import { PageBody, PageHeader } from "@/components/page-header"
import type { Audience, Level } from "@/lib/academics"
import { requireTenantAdmin } from "@/lib/access"
import { createServerApiClient } from "@/lib/api/server"
import { getText } from "@/lib/tenant"
import { academicMessages } from "@/messages/academics.pt-BR"
import { LevelsManager } from "./levels-manager"

export async function generateMetadata() {
  const t = await getText()
  return { title: t(academicMessages.levels.title) }
}

/** Levels with competencies and the audiences of the tenant (task 040). Tenant admins only. */
export default async function LevelsPage() {
  await requireTenantAdmin()
  const api = createServerApiClient()
  const [t, levels, audiences] = await Promise.all([
    getText(),
    api.get<Level[]>("/api/levels?includeInactive=true"),
    api.get<Audience[]>("/api/audiences"),
  ])
  if (!levels.ok || !audiences.ok) throw new Error("Could not load levels and audiences.")

  return (
    <PageBody>
      <PageHeader title={t(academicMessages.levels.title)} description={t(academicMessages.levels.description)} />
      <LevelsManager levels={levels.data} audiences={audiences.data} />
    </PageBody>
  )
}
