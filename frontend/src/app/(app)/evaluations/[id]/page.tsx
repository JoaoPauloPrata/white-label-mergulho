import { notFound } from "next/navigation"
import { Suspense } from "react"
import { PageBody } from "@/components/page-header"
import { schoolApi } from "@/lib/access"
import { requireCurrentUser } from "@/lib/user"
import { EvaluationSheet, type Evaluation } from "./evaluation-sheet"
import { LoadingState } from "@/components/ui/spinner"

/** Evaluation sheet and result (tasks 071–073). */
export default function EvaluationPage({ params }: PageProps<"/evaluations/[id]">) {
  return (
    <PageBody>
      <Suspense fallback={<LoadingState className="min-h-80" />}>
        <Content params={params} />
      </Suspense>
    </PageBody>
  )
}

async function Content({ params }: { params: PageProps<"/evaluations/[id]">["params"] }) {
  const { id } = await params
  const [{ school, api }, user] = await Promise.all([schoolApi("viewEvaluations"), requireCurrentUser()])
  const evaluation = await api.get<Evaluation>(`/api/evaluations/${id}`)
  if (!evaluation.ok) notFound()

  return (
    <EvaluationSheet evaluation={evaluation.data} isAuthor={evaluation.data.evaluatorId === user.id}
      canApprove={school.permissions.includes("approveEvaluations")} canPromote={school.permissions.includes("manageStudents")} />
  )
}
