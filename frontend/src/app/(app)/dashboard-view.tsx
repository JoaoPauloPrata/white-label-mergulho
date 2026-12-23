"use client"

import {
  Award,
  Building2,
  CalendarDays,
  ClipboardCheck,
  Gauge,
  RefreshCw,
  Users,
  type LucideIcon,
} from "lucide-react"
import { useRouter } from "next/navigation"
import { useState, useTransition, type FormEvent } from "react"
import { useText } from "@/components/branding-provider"
import { NativeSelect } from "@/components/native-select"
import { selectSchool } from "@/components/shell/actions"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Spinner } from "@/components/ui/spinner"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import type { Role } from "@/lib/access"
import { dashboardMessages as text } from "@/messages/dashboard.pt-BR"
import { evaluationMessages } from "@/messages/evaluations.pt-BR"

export type SchoolDashboard = {
  activeStudents: number
  classes: number
  capacity: number
  occupied: number
  renewalsSoon: number
  activePeriod: { id: string; name: string; startDate: string; endDate: string } | null
  evaluations: Record<string, number>
  byLevel: Record<string, number>
  byPhase: Record<string, number>
  classIndicators: { id: string; name: string; capacity: number | null; enrolled: number; attendanceRate: number | null }[]
  lowAttendance: { studentId: string; name: string; lessons: number; rate: number }[]
  teachers: { userId: string; name: string; classes: number; students: number; attendanceRate: number | null; evaluationsDone: number; evaluationsExpected: number }[]
  newStudents: Record<string, number>
}

export type NetworkDashboard = {
  schools: { id: string; name: string; status: string; activeStudents: number; classes: number; evaluationsDone: number; evaluationsExpected: number }[]
  totals: { activeSchools: number; activeStudents: number; classes: number; evaluationsDone: number; evaluationsExpected: number; certifiedMembers: number }
  newStudents: Record<string, number>
}

const pct = (value: number | null) => (value === null ? "—" : `${Math.round(value * 100)}%`)

/**
 * Universal period filter (task 100), shown beside the page title so the indicators start above the fold.
 * The range lives in the URL: changing it reloads every block.
 */
export function PeriodFilter({ range, from, to }: { range: string; from: string; to: string }) {
  const t = useText()
  const router = useRouter()
  const [navigating, startTransition] = useTransition()
  const go = (href: string) => startTransition(() => router.push(href))

  function apply(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const params = new URLSearchParams({ range: String(form.get("range")) })
    if (form.get("range") === "custom") {
      params.set("from", String(form.get("from")))
      params.set("to", String(form.get("to")))
    }
    go(`/?${params}`)
  }

  return (
    <form onSubmit={apply} className="flex flex-wrap items-center gap-x-3 gap-y-2">
      {navigating && range !== "custom" && <Spinner className="text-primary" />}
      <div className="flex items-center gap-2">
        <label htmlFor="dash-range" className="text-sm font-medium">{text.range}</label>
        <NativeSelect id="dash-range" name="range" defaultValue={range} className="w-52"
          onChange={(e) => e.target.value !== "custom" && go(`/?range=${e.target.value}`)}>
          {Object.entries(text.ranges).map(([key, label]) => <option key={key} value={key}>{t(label)}</option>)}
        </NativeSelect>
      </div>
      {range === "custom" && (
        <>
          <div className="flex items-center gap-2">
            <label htmlFor="dash-from" className="text-sm font-medium">{text.from}</label>
            <Input id="dash-from" name="from" type="date" defaultValue={from} className="h-11 text-base" />
          </div>
          <div className="flex items-center gap-2">
            <label htmlFor="dash-to" className="text-sm font-medium">{text.to}</label>
            <Input id="dash-to" name="to" type="date" defaultValue={to} className="h-11 text-base" />
          </div>
          <Button type="submit" className="h-11" loading={navigating}>{text.apply}</Button>
        </>
      )}
    </form>
  )
}

export function DashboardView({ school, schoolName, network, role }: {
  school: SchoolDashboard | null
  schoolName: string | null
  network: NetworkDashboard | null
  role: Role | null
}) {
  return (
    <div className="flex min-w-0 flex-col gap-6">
      {network && <NetworkBlock data={network} />}
      {/* With the network above, the school block needs its own heading: the page header no longer repeats the name. */}
      {school && <SchoolBlock data={school} role={role} title={network ? schoolName : null} />}
    </div>
  )
}

/**
 * Compact indicator card: label on top, value and icon on one row. The first of a row is `featured`:
 * filled with the tenant primary, like a hero number.
 */
function Kpi({ label, value, hint, icon: Icon, featured = false }: {
  label: string
  value: string | number
  hint?: string
  icon: LucideIcon
  featured?: boolean
}) {
  return (
    <Card className={`[--card-spacing:--spacing(4)] ${featured ? "bg-primary text-primary-foreground shadow-raised shadow-primary/25 ring-0" : ""}`}>
      <CardContent className="flex h-full flex-col gap-2">
        <dt className={`text-sm font-medium ${featured ? "text-primary-foreground/85" : "text-muted-foreground"}`}>{label}</dt>
        <div className="mt-auto flex items-end justify-between gap-2">
          <dd className="flex min-w-0 flex-wrap items-baseline gap-x-2">
            <span className="font-heading text-3xl font-bold tracking-tight tabular-nums">{value}</span>
            {hint && <span className={`text-xs tabular-nums ${featured ? "text-primary-foreground/80" : "text-muted-foreground"}`}>{hint}</span>}
          </dd>
          <span aria-hidden className={`flex size-9 shrink-0 items-center justify-center rounded-xl ${
            featured ? "bg-primary-foreground/15 text-primary-foreground" : "bg-secondary text-secondary-foreground"}`}>
            <Icon className="size-4.5" />
          </span>
        </div>
      </CardContent>
    </Card>
  )
}

/** Single-series horizontal bars: one hue (the tenant primary), values in text ink next to each bar. */
function Bars({ title, data, empty }: { title: string; data: [string, number][]; empty: string }) {
  const max = Math.max(1, ...data.map(([, v]) => v))
  return (
    <Card>
      <CardHeader><CardTitle><h3>{title}</h3></CardTitle></CardHeader>
      <CardContent>
        {data.length === 0 ? <p className="text-sm text-muted-foreground">{empty}</p> : (
          <ul className="flex flex-col gap-2">
            {data.map(([label, value]) => (
              <li key={label} className="grid grid-cols-[minmax(0,8rem)_1fr_auto] items-center gap-2 text-sm" title={`${label}: ${value}`}>
                <span className="truncate">{label}</span>
                <span className="h-2.5 rounded-full bg-muted" aria-hidden>
                  <span className="block h-full rounded-full bg-primary" style={{ width: `${(value / max) * 100}%` }} />
                </span>
                <span className="tabular-nums">{value}</span>
              </li>
            ))}
          </ul>
        )}
      </CardContent>
    </Card>
  )
}

function Insights({ lines }: { lines: string[] }) {
  return (
    <Card>
      <CardHeader><CardTitle><h3>{text.insights}</h3></CardTitle></CardHeader>
      <CardContent>
        <ul className="flex list-disc flex-col gap-1 pl-5 text-sm">
          {lines.map((line) => <li key={line}>{line}</li>)}
        </ul>
      </CardContent>
    </Card>
  )
}

function SchoolBlock({ data, role, title }: { data: SchoolDashboard; role: Role | null; title: string | null }) {
  const t = useText()
  const occupancy = data.capacity ? Math.round((data.occupied / data.capacity) * 100) : null
  const notEvaluated = data.evaluations.notEvaluated ?? 0
  const noLevel = data.byLevel[""] ?? 0

  const insights = [
    occupancy !== null && occupancy >= 90 && t(text.insight.occupancyHigh, { value: String(occupancy) }),
    occupancy !== null && occupancy < 50 && role !== "teacher" && t(text.insight.occupancyLow, { value: String(occupancy) }),
    (data.evaluations.submitted ?? 0) > 0 && t(text.insight.pending, { value: String(data.evaluations.submitted) }),
    notEvaluated > 0 && data.activePeriod && t(text.insight.notEvaluated, { value: String(notEvaluated) }),
    data.lowAttendance.length > 0 && t(text.insight.lowAttendance, { value: String(data.lowAttendance.length) }),
    noLevel > 0 && t(text.insight.noLevel, { value: String(noLevel) }),
  ].filter((x): x is string => typeof x === "string")

  const months = Object.entries(data.newStudents)

  return (
    <section className="flex min-w-0 flex-col gap-4" aria-label={title ?? undefined}>
      {title && <h2 className="font-heading text-xl font-semibold">{title}</h2>}
      <dl className="grid grid-cols-2 gap-4 lg:grid-cols-5">
        <Kpi featured icon={Users} label={t(text.kpis.activeStudents)} value={data.activeStudents} />
        <Kpi icon={CalendarDays} label={t(text.kpis.classes)} value={data.classes} />
        <Kpi icon={Gauge} label={text.kpis.occupancy} value={occupancy === null ? "—" : `${occupancy}%`} hint={`${data.occupied}/${data.capacity}`} />
        <Kpi icon={ClipboardCheck} label={t(text.kpis.pending)} value={data.evaluations.submitted ?? 0} />
        {role !== "teacher" && <Kpi icon={RefreshCw} label={text.kpis.renewals} value={data.renewalsSoon} />}
      </dl>

      <Insights lines={insights.length ? insights : [text.insight.allGood]} />

      <div className="grid min-w-0 gap-4 lg:grid-cols-2">
        <Bars title={t(text.byLevel)} empty={text.none}
          data={Object.entries(data.byLevel).map(([k, v]) => [k || t(text.noLevel), v] as [string, number])} />
        <Bars title={t(text.evaluations)} empty={text.none}
          data={Object.entries(data.evaluations).map(([k, v]) =>
            [t(evaluationMessages.statuses[k as keyof typeof evaluationMessages.statuses] ?? k), v] as [string, number])} />
        <Bars title={t(text.byPhase)} empty={text.none}
          data={Object.entries(data.byPhase).sort().map(([k, v]) => [t(text.phase, { phase: k }), v] as [string, number])} />
        {role !== "teacher" && <Bars title={t(text.growth)} empty={text.none} data={months} />}
      </div>

      <Card>
        <CardHeader><CardTitle><h3>{t(text.classesTitle)}</h3></CardTitle></CardHeader>
        <CardContent className="overflow-x-auto">
          {data.classIndicators.length === 0 ? <p className="text-sm text-muted-foreground">{text.none}</p> : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("{Term:classGroup}")}</TableHead>
                  <TableHead className="text-right">{t(text.enrolled)}</TableHead>
                  <TableHead className="text-right">{text.attendance}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {data.classIndicators.map((c) => (
                  <TableRow key={c.id}>
                    <TableCell>{c.name}</TableCell>
                    <TableCell className="text-right tabular-nums">{c.enrolled}{c.capacity ? `/${c.capacity}` : ""}</TableCell>
                    <TableCell className="text-right tabular-nums">{pct(c.attendanceRate)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </CardContent>
      </Card>

      {data.lowAttendance.length > 0 && (
        <Card>
          <CardHeader><CardTitle><h3>{t(text.lowAttendance)}</h3></CardTitle></CardHeader>
          <CardContent>
            <ul className="flex flex-col gap-1 text-sm">
              {data.lowAttendance.map((s) => (
                <li key={s.studentId} className="flex min-h-11 items-center justify-between gap-2 border-b last:border-0">
                  <a href={`/students/${s.studentId}`} className="underline underline-offset-4">{s.name}</a>
                  <span className="tabular-nums">{pct(s.rate)} · {s.lessons}</span>
                </li>
              ))}
            </ul>
          </CardContent>
        </Card>
      )}

      {data.teachers.length > 0 && (
        <Card>
          <CardHeader><CardTitle><h3>{t(text.teachers)}</h3></CardTitle></CardHeader>
          <CardContent className="overflow-x-auto">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("{Term:teacher}")}</TableHead>
                  <TableHead className="text-right">{t(text.teacherClasses)}</TableHead>
                  <TableHead className="text-right">{t(text.teacherStudents)}</TableHead>
                  <TableHead className="text-right">{text.attendance}</TableHead>
                  <TableHead className="text-right">{t(text.teacherEvaluations)}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {data.teachers.map((x) => (
                  <TableRow key={x.userId}>
                    <TableCell>{x.name}</TableCell>
                    <TableCell className="text-right tabular-nums">{x.classes}</TableCell>
                    <TableCell className="text-right tabular-nums">{x.students}</TableCell>
                    <TableCell className="text-right tabular-nums">{pct(x.attendanceRate)}</TableCell>
                    <TableCell className="text-right tabular-nums">{x.evaluationsDone}/{x.evaluationsExpected}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </CardContent>
        </Card>
      )}
    </section>
  )
}

function NetworkBlock({ data }: { data: NetworkDashboard }) {
  const t = useText()
  const router = useRouter()
  const done = data.totals.evaluationsExpected ? Math.round((data.totals.evaluationsDone / data.totals.evaluationsExpected) * 100) : null

  const [opening, setOpening] = useState<string | null>(null)

  async function open(schoolId: string) {
    setOpening(schoolId)
    if (await selectSchool(schoolId)) router.refresh()
    setOpening(null)
  }

  return (
    <section className="flex min-w-0 flex-col gap-4" aria-label={text.network}>
      <h2 className="font-heading text-xl font-semibold">{text.network}</h2>
      <dl className="grid grid-cols-2 gap-4 md:grid-cols-3 lg:grid-cols-5">
        <Kpi featured icon={Building2} label={t(text.kpis.activeSchools)} value={data.totals.activeSchools} />
        <Kpi icon={Users} label={t(text.kpis.activeStudents)} value={data.totals.activeStudents} />
        <Kpi icon={CalendarDays} label={t(text.kpis.classes)} value={data.totals.classes} />
        <Kpi icon={ClipboardCheck} label={t(text.kpis.evaluationsOnTime)} value={done === null ? "—" : `${done}%`} />
        <Kpi icon={Award} label={text.kpis.certified} value={data.totals.certifiedMembers} />
      </dl>
      <div className="grid min-w-0 gap-4 lg:grid-cols-2">
        <Bars title={t("{Terms:student} por {term:school}")} empty={text.none}
          data={data.schools.map((s) => [s.name, s.activeStudents] as [string, number])} />
        <Bars title={t(text.growth)} empty={text.none} data={Object.entries(data.newStudents)} />
      </div>
      <Card>
        <CardHeader><CardTitle><h3>{t(text.schools)}</h3></CardTitle></CardHeader>
        <CardContent className="overflow-x-auto">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{t("{Term:school}")}</TableHead>
                <TableHead className="text-right">{t("{Terms:student}")}</TableHead>
                <TableHead className="text-right">{t("{Terms:classGroup}")}</TableHead>
                <TableHead className="text-right">{t("{Terms:evaluation}")}</TableHead>
                <TableHead><span className="sr-only">{text.open}</span></TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {data.schools.map((s) => (
                <TableRow key={s.id}>
                  <TableCell>{s.name}</TableCell>
                  <TableCell className="text-right tabular-nums">{s.activeStudents}</TableCell>
                  <TableCell className="text-right tabular-nums">{s.classes}</TableCell>
                  <TableCell className="text-right tabular-nums">{s.evaluationsDone}/{s.evaluationsExpected}</TableCell>
                  <TableCell>
                    {s.status === "active" && (
                      <Button variant="ghost" className="h-11" loading={opening === s.id} disabled={opening !== null} onClick={() => open(s.id)}>
                        {text.open}<span className="sr-only">: {s.name}</span>
                      </Button>
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </CardContent>
      </Card>
    </section>
  )
}
