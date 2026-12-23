"use client"

import { ChevronLeft, ChevronRight, HeartHandshake, Check } from "lucide-react"
import Link from "next/link"
import { useRouter } from "next/navigation"
import { useEffect, useMemo, useState, useTransition } from "react"
import { useText } from "@/components/branding-provider"
import { NativeSelect } from "@/components/native-select"
import { useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from "@/components/ui/sheet"
import { Spinner } from "@/components/ui/spinner"
import { formatDate, formatTime, type Schedule, type StudentPage } from "@/lib/academics"
import { cn } from "@/lib/utils"
import { academicMessages } from "@/messages/academics.pt-BR"
import { scheduleMessages } from "@/messages/schedule.pt-BR"

export type ScheduleClass = {
  id: string
  name: string
  teacherName: string | null
  location: string | null
  capacity: number | null
  activeEnrollments: number
  hasSpecialAttention: boolean
  schedules: Schedule[]
  levels: Record<string, number>
  sessions: { date: string; start: string }[]
}

type Period = "all" | "morning" | "afternoon" | "evening"
type Lesson = { group: ScheduleClass; date: string; weekday: number; start: string; end: string; taken: boolean }

const text = scheduleMessages
const SLOT_MINUTES = 30
const SLOT_HEIGHT = 40 // px per 30 minutes

/** Calendar dates as "yyyy-mm-dd", computed in UTC so no time zone ever shifts a day. */
function addDays(date: string, days: number): string {
  const [y, m, d] = date.split("-").map(Number)
  return new Date(Date.UTC(y, m - 1, d + days)).toISOString().slice(0, 10)
}

function isoWeekday(date: string): number {
  const [y, m, d] = date.split("-").map(Number)
  const day = new Date(Date.UTC(y, m - 1, d)).getUTCDay()
  return day === 0 ? 7 : day
}

function minutes(time: string): number {
  const [h, m] = time.split(":").map(Number)
  return h * 60 + m
}

export function ScheduleView({ classes, date, today, canTakeAttendance }: {
  classes: ScheduleClass[]
  date: string
  today: string
  canTakeAttendance: boolean
}) {
  const t = useText()
  const router = useRouter()
  const [navigating, startTransition] = useTransition()
  const [view, setView] = useState<"week" | "day">("week")
  const [period, setPeriod] = useState<Period>("all")
  const [search, setSearch] = useState("")
  const [selected, setSelected] = useState<Lesson | null>(null)

  const monday = addDays(date, 1 - isoWeekday(date))
  const days = useMemo(
    () => (view === "week" ? Array.from({ length: 7 }, (_, i) => addDays(monday, i)) : [date]),
    [view, monday, date],
  )

  const lessons = useMemo(() => {
    const term = search.trim().toLocaleLowerCase("pt-BR")
    const inPeriod = (start: string) => {
      const h = Number(start.slice(0, 2))
      return period === "all" || (period === "morning" ? h < 12 : period === "afternoon" ? h >= 12 && h < 18 : h >= 18)
    }
    return classes
      .filter((c) => !term || `${c.name} ${c.teacherName ?? ""}`.toLocaleLowerCase("pt-BR").includes(term))
      .flatMap((group) => group.schedules.map((s) => ({ group, s })))
      .filter(({ s }) => inPeriod(s.start))
      .flatMap(({ group, s }) => days
        .filter((d) => isoWeekday(d) === s.weekday)
        .map((d) => ({
          group, date: d, weekday: s.weekday, start: formatTime(s.start), end: formatTime(s.end),
          taken: group.sessions.some((x) => x.date === d && formatTime(x.start) === formatTime(s.start)),
        })))
  }, [classes, days, period, search])

  const first = lessons.length ? Math.min(...lessons.map((l) => minutes(l.start))) : 7 * 60
  const last = lessons.length ? Math.max(...lessons.map((l) => minutes(l.end))) : 12 * 60
  const top = Math.floor(first / 60) * 60
  const bottom = Math.ceil(last / 60) * 60
  const slots = (bottom - top) / SLOT_MINUTES

  function go(target: string) {
    startTransition(() => router.push(`/schedule?date=${target}`))
  }

  const full = classes.filter((c) => c.capacity && c.activeEnrollments >= c.capacity)
  const open = classes.filter((c) => c.capacity && c.activeEnrollments < c.capacity)
  const levels = classes.reduce<Record<string, number>>((all, c) => {
    for (const [name, count] of Object.entries(c.levels)) all[name] = (all[name] ?? 0) + count
    return all
  }, {})

  return (
    <div className="flex min-w-0 flex-col gap-4">
      <div className="flex flex-wrap items-center gap-2">
        <div role="tablist" aria-label={text.tabs.week} className="inline-flex rounded-md border p-1">
          {(["week", "day"] as const).map((v) => (
            <button key={v} role="tab" aria-selected={view === v} onClick={() => setView(v)}
              className={cn("min-h-11 rounded px-4 text-sm font-medium", view === v ? "bg-primary text-primary-foreground" : "text-muted-foreground")}>
              {text.tabs[v]}
            </button>
          ))}
        </div>
        <Button variant="ghost" size="icon" className="size-11" aria-label={view === "week" ? text.previousWeek : text.previousDay}
          onClick={() => go(addDays(date, view === "week" ? -7 : -1))}>
          <ChevronLeft aria-hidden />
        </Button>
        <Button variant="outline" className="h-11" onClick={() => go(today)}>{text.thisWeek}</Button>
        <Button variant="ghost" size="icon" className="size-11" aria-label={view === "week" ? text.nextWeek : text.nextDay}
          onClick={() => go(addDays(date, view === "week" ? 7 : 1))}>
          <ChevronRight aria-hidden />
        </Button>
        <p className="text-sm font-medium tabular-nums" aria-live="polite">
          {view === "week"
            ? t(text.weekOf, { from: formatDate(monday), to: formatDate(addDays(monday, 6)) })
            : `${academicMessages.classes.weekdays[isoWeekday(date)]}, ${formatDate(date)}`}
        </p>
        {navigating && <Spinner className="text-primary" />}
        <Link href="/schedule/report" className="ml-auto inline-flex min-h-11 items-center text-sm underline underline-offset-4">
          {text.tabs.report}
        </Link>
      </div>

      <div className="flex flex-wrap items-end gap-3">
        <div className="flex w-full flex-col gap-2 sm:w-40">
          <label htmlFor="period" className="text-sm font-medium">{text.periodOfDay}</label>
          <NativeSelect id="period" value={period} onChange={(e) => setPeriod(e.target.value as Period)}>
            {(Object.keys(text.periods) as Period[]).map((p) => <option key={p} value={p}>{text.periods[p]}</option>)}
          </NativeSelect>
        </div>
        <div className="flex min-w-0 flex-1 basis-56 flex-col gap-2">
          <label htmlFor="schedule-search" className="text-sm font-medium">{t(text.search)}</label>
          <Input id="schedule-search" type="search" value={search} onChange={(e) => setSearch(e.target.value)} className="h-11 text-base" />
        </div>
      </div>

      <section aria-label={text.occupancy} className="flex flex-wrap gap-2 text-sm">
        <Badge variant="destructive">{text.full}: {full.length}</Badge>
        <Badge variant="success">{text.withVacancies}: {open.length}</Badge>
        <Badge variant="outline">{text.noLimit}: {classes.length - full.length - open.length}</Badge>
        {Object.entries(levels).sort().map(([name, count]) => (
          <Badge key={name || "none"} variant="outline">{name || t(text.noLevel)}: {count}</Badge>
        ))}
      </section>

      {lessons.length === 0 ? (
        <p className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{t(text.empty)}</p>
      ) : (
        <div className="isolate overflow-x-auto rounded-md border">
          <div className="grid" style={{ gridTemplateColumns: `3.5rem repeat(${days.length}, minmax(9rem, 1fr))` }}>
            <div className="sticky left-0 z-10 border-b bg-background" />
            {days.map((d) => (
              <div key={d} className={cn("border-b border-l px-2 py-2 text-center text-sm font-medium", d === today && "bg-muted")}>
                {academicMessages.classes.weekdaysShort[isoWeekday(d)]} {formatDate(d).slice(0, 5)}
              </div>
            ))}
            <div className="sticky left-0 z-10 bg-background">
              {Array.from({ length: slots }, (_, i) => (
                <div key={i} className="border-b pr-1 text-right text-xs text-muted-foreground tabular-nums" style={{ height: SLOT_HEIGHT }}>
                  {i % 2 === 0 ? `${String((top + i * SLOT_MINUTES) / 60).padStart(2, "0")}:00` : ""}
                </div>
              ))}
            </div>
            {days.map((d) => (
              <div key={d} className="relative border-l" style={{ height: slots * SLOT_HEIGHT }}>
                {Array.from({ length: slots }, (_, i) => (
                  <div key={i} className="border-b border-dashed" style={{ height: SLOT_HEIGHT }} />
                ))}
                {lessons.filter((l) => l.date === d).map((lesson) => (
                  <button key={`${lesson.group.id}-${lesson.start}`} onClick={() => setSelected(lesson)}
                    className="absolute inset-x-1 flex flex-col overflow-hidden rounded-md border border-primary/40 bg-secondary p-1.5 text-left text-xs text-secondary-foreground focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
                    style={{
                      top: ((minutes(lesson.start) - top) / SLOT_MINUTES) * SLOT_HEIGHT + 1,
                      height: Math.max(((minutes(lesson.end) - minutes(lesson.start)) / SLOT_MINUTES) * SLOT_HEIGHT - 2, 36),
                    }}>
                    <span className="flex items-center gap-1 font-semibold">
                      <span className="truncate">{lesson.group.name}</span>
                      {lesson.group.hasSpecialAttention && <HeartHandshake aria-label={t(text.specialAttention)} className="size-3.5 shrink-0" />}
                      {lesson.taken && <Check aria-label={text.attendanceTaken} className="size-3.5 shrink-0" />}
                    </span>
                    <span className="tabular-nums">{lesson.start}–{lesson.end}</span>
                    <span className="truncate">
                      {lesson.group.capacity ? `${lesson.group.activeEnrollments}/${lesson.group.capacity}` : lesson.group.activeEnrollments}
                      {lesson.group.teacherName ? ` · ${lesson.group.teacherName}` : ""}
                    </span>
                  </button>
                ))}
              </div>
            ))}
          </div>
        </div>
      )}

      <ClassPanel lesson={selected} canTakeAttendance={canTakeAttendance} today={today} onClose={() => setSelected(null)} />
    </div>
  )
}

function ClassPanel({ lesson, canTakeAttendance, today, onClose }: {
  lesson: Lesson | null
  canTakeAttendance: boolean
  today: string
  onClose: () => void
}) {
  const t = useText()
  const api = useSchoolApi()
  const [students, setStudents] = useState<{ id: string; page: StudentPage } | null>(null)
  const group = lesson?.group
  const groupId = group?.id

  useEffect(() => {
    if (!groupId) return
    let cancelled = false
    void api.get<StudentPage>(`/api/students?classGroupId=${groupId}&status=active&pageSize=100`).then((r) => {
      if (!cancelled && r.ok) setStudents({ id: groupId, page: r.data })
    })
    return () => {
      cancelled = true
    }
  }, [api, groupId])

  const attendanceHref = lesson
    ? `/schedule/attendance?classGroupId=${lesson.group.id}&date=${lesson.date}&start=${lesson.start}`
    : "#"

  return (
    <Sheet open={!!lesson} onOpenChange={(open) => !open && onClose()}>
      <SheetContent className="w-[min(28rem,calc(100vw-24px))] overflow-y-auto">
        {group && lesson && (
          <>
            <SheetHeader>
              <SheetTitle>{group.name}</SheetTitle>
              <SheetDescription>
                {[group.teacherName, group.location, `${formatDate(lesson.date)} ${lesson.start}–${lesson.end}`].filter(Boolean).join(" · ")}
              </SheetDescription>
            </SheetHeader>
            <div className="flex flex-col gap-4 px-4 pb-6">
              <dl className="grid grid-cols-2 gap-2 text-sm">
                <dt className="text-muted-foreground">{text.panel.capacity}</dt>
                <dd>{group.capacity ?? text.panel.unlimited}</dd>
                <dt className="text-muted-foreground">{text.panel.vacancies}</dt>
                <dd>{group.capacity ? Math.max(0, group.capacity - group.activeEnrollments) : text.panel.unlimited}</dd>
                <dt className="text-muted-foreground">{text.panel.schedule}</dt>
                <dd>{group.schedules.map((s) => `${academicMessages.classes.weekdaysShort[s.weekday]} ${formatTime(s.start)}`).join(", ")}</dd>
              </dl>
              {lesson.date <= today && (
                <Button className="h-11" render={<Link href={attendanceHref} />}>
                  {canTakeAttendance ? text.panel.takeAttendance : text.panel.seeAttendance}
                </Button>
              )}
              <section className="flex flex-col gap-2">
                <h3 className="text-sm font-medium">{t(text.panel.students)}</h3>
                <ul className="flex flex-col gap-1 text-sm">
                  {students?.id !== group.id && (
                    <li role="status" className="flex items-center gap-2 text-muted-foreground"><Spinner decorative />{text.panel.loading}</li>
                  )}
                  {students?.id === group.id && students.page.items.map((s) => (
                    <li key={s.id} className="flex min-h-11 items-center justify-between gap-2 border-b last:border-0">
                      <span className="flex min-w-0 items-center gap-1 truncate">
                        {s.specialAttention && <HeartHandshake aria-label={academicMessages.students.specialAttention} className="size-4 shrink-0 text-primary" />}
                        {s.fullName}
                      </span>
                      <span className="shrink-0 text-muted-foreground">{s.levelName ?? t(text.noLevel)}</span>
                    </li>
                  ))}
                </ul>
              </section>
            </div>
          </>
        )}
      </SheetContent>
    </Sheet>
  )
}
