import { Suspense } from "react"
import { PageBody, PageHeader } from "@/components/page-header"
import { schoolApi } from "@/lib/access"
import { getCurrentTenant } from "@/lib/tenant"
import { ScheduleView, type ScheduleClass } from "./schedule-view"
import { LoadingState } from "@/components/ui/spinner"

export async function generateMetadata() {
  const tenant = await getCurrentTenant()
  return { title: tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.schedule : undefined }
}

/** Weekly and daily schedule of the active school (task 060). */
export default function SchedulePage({ searchParams }: PageProps<"/schedule">) {
  return (
    <PageBody>
      <Suspense fallback={<LoadingState className="min-h-80" />}>
        <Content searchParams={searchParams} />
      </Suspense>
    </PageBody>
  )
}

async function Content({ searchParams }: { searchParams: PageProps<"/schedule">["searchParams"] }) {
  const params = await searchParams
  const requested = typeof params.date === "string" && /^\d{4}-\d{2}-\d{2}$/.test(params.date) ? params.date : null
  const date = requested ?? todayInBrazil()

  const { school, api } = await schoolApi("viewSchedule")
  const [tenant, week] = await Promise.all([getCurrentTenant(), api.get<ScheduleClass[]>(`/api/schedule?week=${date}`)])
  if (!week.ok) throw new Error(`Could not load the schedule: ${week.error.code}`)

  return (
    <>
      <PageHeader title={tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.schedule : ""} />
      <ScheduleView classes={week.data} date={date} today={todayInBrazil()}
        canTakeAttendance={school.permissions.includes("takeAttendance")} />
    </>
  )
}

/** Calendar date of the school (Brazil), as "yyyy-mm-dd". */
function todayInBrazil(): string {
  return new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(new Date())
}
