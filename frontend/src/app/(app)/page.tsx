import { Suspense } from "react"
import { PageBody, PageHeader } from "@/components/page-header"
import { getActiveSchool, getMySchools } from "@/lib/access"
import { createServerApiClient } from "@/lib/api/server"
import { getCurrentTenant, getText, redirectPlatformOperator } from "@/lib/tenant"
import { messages } from "@/messages/pt-BR"
import { DashboardView, PeriodFilter, type NetworkDashboard, type SchoolDashboard } from "./dashboard-view"
import { LoadingState } from "@/components/ui/spinner"

type Range = "month" | "days30" | "year" | "period" | "all" | "custom"

/** One route for every role (task 100): the blocks follow the role in the active school. */
export default function Home({ searchParams }: PageProps<"/">) {
  return (
    <PageBody>
      <Suspense fallback={<LoadingState className="min-h-80" />}>
        <Content searchParams={searchParams} />
      </Suspense>
    </PageBody>
  )
}

function today(): string {
  return new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(new Date())
}

function rangeDates(range: Range, from?: string, to?: string): { from: string; to: string } {
  const t = today()
  const [y, m, d] = t.split("-").map(Number)
  const minus = (days: number) => new Date(Date.UTC(y, m - 1, d - days)).toISOString().slice(0, 10)
  switch (range) {
    case "days30": return { from: minus(30), to: t }
    case "year": return { from: `${y}-01-01`, to: t }
    case "all": return { from: "2000-01-01", to: t }
    case "custom": return { from: from && /^\d{4}-\d{2}-\d{2}$/.test(from) ? from : minus(30), to: to && /^\d{4}-\d{2}-\d{2}$/.test(to) ? to : t }
    default: return { from: `${t.slice(0, 7)}-01`, to: t }
  }
}

async function Content({ searchParams }: { searchParams: PageProps<"/">["searchParams"] }) {
  await redirectPlatformOperator()
  const params = await searchParams
  const read = (k: string) => (typeof params[k] === "string" ? (params[k] as string) : undefined)
  const range = (["month", "days30", "year", "period", "all", "custom"].includes(read("range") ?? "") ? read("range") : "month") as Range

  const [t, tenant, mine, school] = await Promise.all([getText(), getCurrentTenant(), getMySchools(), getActiveSchool()])
  const isAdmin = mine.isTenantAdmin || mine.isPlatformAdmin
  let dates = rangeDates(range, read("from"), read("to"))

  let schoolData: SchoolDashboard | null = null
  if (school?.permissions.includes("viewDashboard")) {
    const api = createServerApiClient({ schoolId: school.id })
    let result = await api.get<SchoolDashboard>(`/api/dashboard/school?from=${dates.from}&to=${dates.to}`)
    if (range === "period" && result.ok && result.data.activePeriod) {
      dates = { from: result.data.activePeriod.startDate, to: result.data.activePeriod.endDate }
      result = await api.get<SchoolDashboard>(`/api/dashboard/school?from=${dates.from}&to=${dates.to}`)
    }
    if (result.ok) schoolData = result.data
  }

  let network: NetworkDashboard | null = null
  if (isAdmin) {
    const result = await createServerApiClient().get<NetworkDashboard>(`/api/dashboard/network?from=${dates.from}&to=${dates.to}`)
    if (result.ok) network = result.data
  }

  const title = tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.dashboard : ""
  // The active school is already in the top bar selector, so the header only explains its absence.
  return (
    <>
      <PageHeader title={title} description={!school && isAdmin ? t(messages.dashboard.adminWithoutSchool) : undefined}
        actions={<PeriodFilter range={range} from={dates.from} to={dates.to} />} />
      <DashboardView school={schoolData} schoolName={school?.name ?? null} network={network} role={school?.role ?? null} />
    </>
  )
}
