import { Suspense } from "react"
import { PageBody, PageHeader } from "@/components/page-header"
import type { ClassGroupItem } from "@/lib/academics"
import { schoolApi } from "@/lib/access"
import { scheduleMessages } from "@/messages/schedule.pt-BR"
import { ReportView, type Report } from "./report-view"
import { LoadingState } from "@/components/ui/spinner"

export const metadata = { title: scheduleMessages.report.title }

/** Attendance report per class and student, with traffic light and consecutive absences (task 062). */
export default function ReportPage({ searchParams }: PageProps<"/schedule/report">) {
  return (
    <PageBody>
      <PageHeader title={scheduleMessages.report.title} />
      <Suspense fallback={<LoadingState className="min-h-60" />}>
        <Content searchParams={searchParams} />
      </Suspense>
    </PageBody>
  )
}

async function Content({ searchParams }: { searchParams: PageProps<"/schedule/report">["searchParams"] }) {
  const params = await searchParams
  const read = (key: string) => (typeof params[key] === "string" ? (params[key] as string) : undefined)
  const today = new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(new Date())
  const to = read("to") ?? today
  const from = read("from") ?? `${today.slice(0, 7)}-01`
  const classGroupId = read("classGroupId")

  const { api } = await schoolApi("viewSchedule")
  const [report, classes] = await Promise.all([
    api.get<Report>(`/api/reports/attendance?from=${from}&to=${to}${classGroupId ? `&classGroupId=${classGroupId}` : ""}`),
    api.get<ClassGroupItem[]>("/api/classes"),
  ])
  if (!classes.ok) throw new Error("Could not load the classes.")

  return (
    <ReportView report={report.ok ? report.data : null} error={report.ok ? null : report.error.title}
      classes={classes.data.filter((c) => !c.holding)} from={from} to={to} classGroupId={classGroupId ?? ""} />
  )
}
