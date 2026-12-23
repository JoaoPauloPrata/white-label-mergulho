import { notFound } from "next/navigation"
import { Suspense } from "react"
import { PageBody } from "@/components/page-header"
import { LoadingState } from "@/components/ui/spinner"
import type { ClassGroupItem, Level, StudentProfile } from "@/lib/academics"
import { schoolApi } from "@/lib/access"
import { StudentProfileView, type EvaluationSummary } from "./student-profile"
import {
  StudentRecords,
  type StudentHistory,
  type StudentNote,
} from "./student-records"

/** Student profile (task 046): personal data, guardian (hidden from teachers), classes and history. */
export default function StudentPage({ params }: PageProps<"/students/[id]">) {
  return (
    <PageBody>
      <Suspense fallback={<LoadingState className="min-h-40" />}>
        <Content params={params} />
      </Suspense>
    </PageBody>
  )
}

async function Content({
  params,
}: {
  params: PageProps<"/students/[id]">["params"]
}) {
  const { id } = await params
  const { school, api } = await schoolApi("viewStudents")
  const canSeeEvaluations = school.permissions.includes("viewEvaluations")
  const [student, classes, levels, evaluations, history, notes] =
    await Promise.all([
      api.get<StudentProfile>(`/api/students/${id}`),
      api.get<ClassGroupItem[]>("/api/classes"),
      api.get<Level[]>("/api/levels"),
      canSeeEvaluations
        ? api.get<EvaluationSummary[]>(`/api/students/${id}/evaluations`)
        : Promise.resolve(null),
      api.get<StudentHistory>(`/api/students/${id}/history`),
      api.get<StudentNote[]>(`/api/students/${id}/notes`),
    ])
  if (!student.ok) notFound()
  if (!classes.ok || !levels.ok)
    throw new Error("Could not load classes and levels.")

  return (
    <>
      <StudentProfileView
        student={student.data}
        classes={classes.data}
        levels={levels.data}
        canManage={school.permissions.includes("manageStudents")}
        evaluations={evaluations?.ok ? evaluations.data : []}
      />
      {history.ok && notes.ok && (
        <StudentRecords
          studentId={id}
          history={history.data}
          notes={notes.data}
        />
      )}
    </>
  )
}
