import { PageBody, PageHeader } from "@/components/page-header"
import type { Audience, Level } from "@/lib/academics"
import { requireTenantAdmin } from "@/lib/access"
import type { EvaluationModel } from "@/lib/evaluation-scale"
import { createServerApiClient } from "@/lib/api/server"
import { getText, redirectPlatformOperator } from "@/lib/tenant"
import { academicMessages } from "@/messages/academics.pt-BR"
import { EvaluationScaleEditor } from "./evaluation-scale-editor"
import { LevelsManager } from "./levels-manager"

export async function generateMetadata() {
  const t = await getText()
  return { title: t(academicMessages.levels.title) }
}

/** Levels with competencies, audiences (task 040) and the evaluation scale (task 075) of the tenant. Tenant admins only. */
export default async function LevelsPage() {
  await requireTenantAdmin()
  await redirectPlatformOperator()
  const api = createServerApiClient()
  const [t, levels, audiences, model] = await Promise.all([
    getText(),
    api.get<Level[]>("/api/levels?includeInactive=true"),
    api.get<Audience[]>("/api/audiences"),
    api.get<EvaluationModel>("/api/evaluation-model"),
  ])
  if (!levels.ok || !audiences.ok || !model.ok) throw new Error("Could not load levels, audiences and the evaluation model.")

  return (
    <PageBody>
      <PageHeader title={t(academicMessages.levels.title)} description={t(academicMessages.levels.description)} />
      <LevelsManager levels={levels.data} audiences={audiences.data} />
      <EvaluationScaleEditor model={model.data} />
    </PageBody>
  )
}
