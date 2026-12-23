// TEMPORARY visual check of the dashboard layout; delete before committing.
import { PageBody, PageHeader } from "@/components/page-header"
import { DashboardView, PeriodFilter, type NetworkDashboard, type SchoolDashboard } from "../(app)/dashboard-view"

const network: NetworkDashboard = {
  schools: [{ id: "s1", name: "Unidade Centro", status: "active", activeStudents: 63, classes: 9, evaluationsDone: 33, evaluationsExpected: 63 }],
  totals: { activeSchools: 1, activeStudents: 63, classes: 9, evaluationsDone: 33, evaluationsExpected: 63, certifiedMembers: 0 },
  newStudents: {},
}

const school: SchoolDashboard = {
  activeStudents: 63, classes: 9, capacity: 90, occupied: 63, renewalsSoon: 4,
  activePeriod: { id: "p", name: "1º semestre", startDate: "2026-07-01", endDate: "2026-12-31" },
  evaluations: { notEvaluated: 30, draft: 5, submitted: 8, completed: 20 },
  byLevel: { "Nível 1": 20, "Nível 2": 25, "Nível 3": 18 },
  byPhase: { "1": 30, "2": 33 },
  classIndicators: [{ id: "c1", name: "Turma A", capacity: 10, enrolled: 8, attendanceRate: 0.82 }],
  lowAttendance: [],
  teachers: [{ userId: "u", name: "Ana", classes: 3, students: 20, attendanceRate: 0.8, evaluationsDone: 10, evaluationsExpected: 20 }],
  newStudents: { "2026-11": 5, "2026-12": 3 },
}

export default async function Preview({ searchParams }: { searchParams: Promise<Record<string, string>> }) {
  const p = await searchParams
  const range = p.range ?? "month"
  return (
    <div className="flex min-h-svh">
      <div className="hidden w-64 shrink-0 bg-sidebar md:block" />
      <div className="flex min-w-0 flex-1 flex-col">
        <div className="h-16 shrink-0" />
        <PageBody>
          <PageHeader title="Painel" actions={<PeriodFilter range={range} from="2026-12-01" to="2026-12-23" />} />
          <DashboardView school={school} schoolName="Unidade Centro" network={network} role="manager" />
        </PageBody>
      </div>
    </div>
  )
}
