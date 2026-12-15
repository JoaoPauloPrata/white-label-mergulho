import { notFound } from "next/navigation"
import { Suspense } from "react"
import { PageBody } from "@/components/page-header"
import type { ClassGroupItem, Level, StudentProfile } from "@/lib/academics"
import { schoolApi } from "@/lib/access"
import { StudentProfileView } from "./student-profile"

/** Student profile (task 046): personal data, guardian (hidden from teachers), classes and history. */
export default function StudentPage({ params }: PageProps<"/students/[id]">) {
  return (
    <PageBody>
      <Suspense fallback={<div className="h-40" aria-busy="true" />}>
        <Content params={params} />
      </Suspense>
    </PageBody>
  )
}

async function Content({ params }: { params: PageProps<"/students/[id]">["params"] }) {
  const { id } = await params
  const { school, api } = await schoolApi("viewStudents")
  const [student, classes, levels] = await Promise.all([
    api.get<StudentProfile>(`/api/students/${id}`),
    api.get<ClassGroupItem[]>("/api/classes"),
    api.get<Level[]>("/api/levels"),
  ])
  if (!student.ok) notFound()
  if (!classes.ok || !levels.ok) throw new Error("Could not load classes and levels.")

  return (
    <StudentProfileView
      student={student.data}
      classes={classes.data}
      levels={levels.data}
      canManage={school.permissions.includes("manageStudents")}
    />
  )
}
