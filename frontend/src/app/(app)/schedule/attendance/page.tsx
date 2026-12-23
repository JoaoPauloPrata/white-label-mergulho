import { notFound } from "next/navigation"
import { Suspense } from "react"
import { PageBody } from "@/components/page-header"
import { schoolApi } from "@/lib/access"
import { AttendanceSheet, type Sheet } from "./attendance-sheet"
import { LoadingState } from "@/components/ui/spinner"

/** Attendance of one lesson (task 061). Everyone starts present. */
export default function AttendancePage({ searchParams }: PageProps<"/schedule/attendance">) {
  return (
    <PageBody>
      <Suspense fallback={<LoadingState className="min-h-80" />}>
        <Content searchParams={searchParams} />
      </Suspense>
    </PageBody>
  )
}

async function Content({ searchParams }: { searchParams: PageProps<"/schedule/attendance">["searchParams"] }) {
  const params = await searchParams
  const read = (key: string) => (typeof params[key] === "string" ? (params[key] as string) : "")
  const [classGroupId, date, start] = [read("classGroupId"), read("date"), read("start")]
  if (!classGroupId || !/^\d{4}-\d{2}-\d{2}$/.test(date) || !/^\d{2}:\d{2}$/.test(start)) notFound()

  const { school, api } = await schoolApi("viewSchedule")
  const sheet = await api.get<Sheet>(`/api/classes/${classGroupId}/attendance?date=${date}&start=${start}`)
  if (!sheet.ok) notFound()

  return <AttendanceSheet sheet={sheet.data} canTake={school.permissions.includes("takeAttendance")} />
}
