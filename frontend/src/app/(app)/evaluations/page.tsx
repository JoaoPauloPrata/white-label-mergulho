import { Suspense } from "react"
import { PageBody, PageHeader } from "@/components/page-header"
import type { ClassGroupItem } from "@/lib/academics"
import { schoolApi } from "@/lib/access"
import { getCurrentTenant, getText } from "@/lib/tenant"
import { evaluationMessages } from "@/messages/evaluations.pt-BR"
import { EvaluationsView, type EvaluationItem } from "./evaluations-view"
import { LoadingState } from "@/components/ui/spinner"

export async function generateMetadata() {
  const tenant = await getCurrentTenant()
  return { title: tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.evaluations : undefined }
}

/** Evaluations of the active period, with queues and contextual actions (task 072). */
export default function EvaluationsPage() {
  return (
    <PageBody>
      <Suspense fallback={<LoadingState className="min-h-60" />}>
        <Content />
      </Suspense>
    </PageBody>
  )
}

async function Content() {
  const { school, api } = await schoolApi("viewEvaluations")
  const [t, tenant, list, classes] = await Promise.all([
    getText(),
    getCurrentTenant(),
    api.get<EvaluationItem[]>("/api/evaluations"),
    api.get<ClassGroupItem[]>("/api/classes"),
  ])
  const title = tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.evaluations : ""

  return (
    <>
      <PageHeader title={title} description={t(evaluationMessages.description)} />
      {list.ok ? (
        <EvaluationsView items={list.data} classes={classes.ok ? classes.data.filter((c) => !c.holding) : []}
          canEvaluate={school.permissions.includes("evaluateStudents")}
          canApprove={school.permissions.includes("approveEvaluations")}
          canPromote={school.permissions.includes("manageStudents")} />
      ) : (
        <p role="alert" className="rounded-md border border-dashed p-6 text-center text-muted-foreground">
          {t(evaluationMessages.noPeriod)}
        </p>
      )}
    </>
  )
}
