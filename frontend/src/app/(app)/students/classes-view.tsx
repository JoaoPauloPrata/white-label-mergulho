"use client"

import { HeartHandshake, Plus, Trash2 } from "lucide-react"
import Link from "next/link"
import { useEffect, useState, type FormEvent } from "react"
import { useText } from "@/components/branding-provider"
import { FormField } from "@/components/form-field"
import { LevelBadge } from "@/components/level-badge"
import { NativeSelect } from "@/components/native-select"
import { useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import { formatTime, type Audience, type ClassGroupItem, type Level, type Schedule, type StaffOption } from "@/lib/academics"
import { useAction } from "@/lib/use-action"
import { academicMessages } from "@/messages/academics.pt-BR"

const text = academicMessages.classes
const common = academicMessages.common

/** Classes of the active school with occupancy and schedule (task 041) and the holding classes (042). */
export function ClassesView({ classes, levels, staff, audiences, canManage, showInactive }: {
  classes: ClassGroupItem[]
  levels: Level[]
  staff: StaffOption[]
  audiences: Audience[]
  canManage: boolean
  showInactive: boolean
}) {
  const t = useText()
  const api = useSchoolApi()
  const { run, pending, isPending } = useAction()
  const [editing, setEditing] = useState<ClassGroupItem | "new" | null>(null)
  const regular = classes.filter((c) => !c.holding)
  const holding = classes.filter((c) => c.holding)

  return (
    <div className="flex min-w-0 flex-col gap-6">
      {canManage && (
        <div className="flex flex-wrap items-center justify-between gap-3">
          <Link href={`/students?tab=classes${showInactive ? "" : "&inactive=1"}`}
            className="inline-flex min-h-11 items-center text-sm underline underline-offset-4">
            {showInactive ? t(text.tab) : t(text.showInactive)}
          </Link>
          <Button className="h-11" onClick={() => setEditing("new")}>
            <Plus aria-hidden />
            {t(text.create)}
          </Button>
        </div>
      )}

      <ul className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
        {regular.map((group) => (
          <li key={group.id}>
            <Card className={group.isActive ? "h-full" : "h-full opacity-70"}>
              <CardHeader>
                <CardTitle className="flex min-w-0 items-start justify-between gap-2">
                  <h3 className="truncate">{group.name}</h3>
                  {group.hasSpecialAttention && (
                    <HeartHandshake aria-label={t(text.specialAttention)} className="size-5 shrink-0 text-primary" />
                  )}
                </CardTitle>
              </CardHeader>
              <CardContent className="flex flex-col gap-3">
                <div className="flex flex-wrap gap-2">
                  <LevelBadge name={group.levelName} />
                  {group.location && <Badge variant="outline">{group.location}</Badge>}
                  {!group.isActive && <Badge variant="secondary">{t(common.inactive)}</Badge>}
                </div>
                <p className="text-sm text-muted-foreground">{group.teacherName ?? t(text.noTeacher)}</p>
                <Occupancy count={group.activeEnrollments} capacity={group.capacity} />
                <p className="text-sm tabular-nums">
                  {group.schedules.map((s) => `${text.weekdaysShort[s.weekday]} ${formatTime(s.start)}–${formatTime(s.end)}`).join(" · ") || "—"}
                </p>
                <div className="flex flex-wrap gap-2">
                  <Button variant="outline" className="h-11" render={<Link href={`/students?tab=students&classGroupId=${group.id}`} />}>
                    {t("{Terms:student}")}<span className="sr-only">: {group.name}</span>
                  </Button>
                  {canManage && (
                    <>
                      <Button variant="outline" className="h-11" onClick={() => setEditing(group)}>
                        {common.edit}<span className="sr-only">: {group.name}</span>
                      </Button>
                      <Button variant="ghost" className="h-11" loading={isPending(group.id)} disabled={pending} onClick={() => run(() =>
                        api.post(`/api/classes/${group.id}/${group.isActive ? "deactivate" : "activate"}`),
                        t(group.isActive ? text.deactivated : text.activated), group.id)}>
                        {group.isActive ? text.deactivate : text.activate}<span className="sr-only">: {group.name}</span>
                      </Button>
                    </>
                  )}
                </div>
              </CardContent>
            </Card>
          </li>
        ))}
        {regular.length === 0 && (
          <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground sm:col-span-2 xl:col-span-3">
            {t(text.empty)}
          </li>
        )}
      </ul>

      {holding.length > 0 && (
        <section aria-labelledby="holding-heading" className="flex flex-col gap-2">
          <h2 id="holding-heading" className="font-heading text-lg font-semibold">{t(text.holding)}</h2>
          <p className="text-sm text-muted-foreground">{t(text.holdingHelp)}</p>
          <ul className="flex flex-wrap gap-2">
            {holding.map((group) => (
              <li key={group.id}>
                <Link href={`/students?tab=students&classGroupId=${group.id}&status=${group.holding === "inactive" ? "inactive" : "active"}`}
                  className="inline-flex min-h-11 items-center gap-2 rounded-md border px-3 text-sm hover:bg-muted">
                  {group.name}
                  <Badge variant="secondary" className="tabular-nums">{group.activeEnrollments}</Badge>
                </Link>
              </li>
            ))}
          </ul>
        </section>
      )}

      {editing && (
        <ClassDialog group={editing === "new" ? null : editing} levels={levels} staff={staff} audiences={audiences}
          onClose={() => setEditing(null)} />
      )}
    </div>
  )
}

function Occupancy({ count, capacity }: { count: number; capacity: number | null }) {
  const t = useText()
  if (!capacity) return <p className="text-sm">{t(text.occupancyNoLimit, { count: String(count) })}</p>
  const percent = Math.min(100, Math.round((count / capacity) * 100))
  return (
    <div className="flex flex-col gap-1">
      <p className="text-sm tabular-nums">{t(text.occupancy, { count: String(count), capacity: String(capacity) })}</p>
      <div className="h-2 overflow-hidden rounded-full bg-muted" role="presentation">
        <div className={percent >= 100 ? "h-full bg-destructive" : "h-full bg-primary"} style={{ width: `${percent}%` }} />
      </div>
    </div>
  )
}

function ClassDialog({ group, levels, staff, audiences, onClose }: {
  group: ClassGroupItem | null
  levels: Level[]
  staff: StaffOption[]
  audiences: Audience[]
  onClose: () => void
}) {
  const t = useText()
  const api = useSchoolApi()
  const { run, pending, error, fieldErrors } = useAction()
  const [schedules, setSchedules] = useState<(Schedule & { key: string })[]>(() =>
    (group?.schedules ?? []).map((s) => ({ ...s, start: formatTime(s.start), end: formatTime(s.end), key: crypto.randomUUID() })))
  const [coordinators, setCoordinators] = useState<string[]>([])
  const [loadedCoordinators, setLoadedCoordinators] = useState(!group)

  // The list does not carry coordinators: load them so saving never drops the assignments (Azulia FUNC-11).
  useEffect(() => {
    if (!group) return
    let cancelled = false
    void api.get<{ coordinatorIds: string[] }>(`/api/classes/${group.id}`).then((result) => {
      if (cancelled) return
      if (result.ok) setCoordinators(result.data.coordinatorIds)
      setLoadedCoordinators(true)
    })
    return () => {
      cancelled = true
    }
  }, [api, group])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const body = {
      name: form.get("name"),
      levelId: form.get("levelId") || null,
      teacherId: form.get("teacherId") || null,
      capacity: form.get("capacity") ? Number(form.get("capacity")) : null,
      location: form.get("location") || null,
      audienceId: form.get("audienceId") || null,
      schedules: schedules.map(({ weekday, start, end }) => ({ weekday: Number(weekday), start: `${start}:00`, end: `${end}:00` })),
      coordinatorIds: coordinators,
    }
    const done = await run(() => (group ? api.put(`/api/classes/${group.id}`, body) : api.post("/api/classes", body)), common.saved)
    if (done !== undefined) onClose()
  }

  const coordinatorOptions = staff.filter((s) => s.role === "coordinator")

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90svh] overflow-y-auto sm:max-w-xl">
        <DialogHeader>
          <DialogTitle>{t(group ? text.edit : text.create)}</DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          <FormField id="cg-name" label={text.name} error={fieldErrors.name}>
            {(p) => <Input {...p} name="name" required maxLength={120} defaultValue={group?.name} className="h-11 text-base" />}
          </FormField>
          <div className="grid gap-3 sm:grid-cols-2">
            <FormField id="cg-teacher" label={t(text.teacher)}>
              {(p) => (
                <NativeSelect {...p} name="teacherId" defaultValue={group?.teacherId ?? ""}>
                  <option value="">{t(text.noTeacher)}</option>
                  {staff.map((s) => <option key={s.userId} value={s.userId}>{s.fullName}</option>)}
                </NativeSelect>
              )}
            </FormField>
            <FormField id="cg-level" label={t(text.level)}>
              {(p) => (
                <NativeSelect {...p} name="levelId" defaultValue={group?.levelId ?? ""}>
                  <option value="">{t(academicMessages.level.none)}</option>
                  {levels.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}
                </NativeSelect>
              )}
            </FormField>
            <FormField id="cg-capacity" label={text.capacity}>
              {(p) => <Input {...p} name="capacity" type="number" min={1} max={1000} inputMode="numeric" defaultValue={group?.capacity ?? ""} className="h-11 text-base" />}
            </FormField>
            <FormField id="cg-location" label={t(text.location)}>
              {(p) => <Input {...p} name="location" maxLength={60} defaultValue={group?.location ?? ""} className="h-11 text-base" />}
            </FormField>
            {audiences.length > 0 && (
              <FormField id="cg-audience" label={t(text.audience)}>
                {(p) => (
                  <NativeSelect {...p} name="audienceId" defaultValue={group?.audienceId ?? ""}>
                    <option value="">—</option>
                    {audiences.map((a) => <option key={a.id} value={a.id}>{a.name}</option>)}
                  </NativeSelect>
                )}
              </FormField>
            )}
          </div>

          <fieldset className="flex flex-col gap-2">
            <legend className="mb-1 text-sm font-medium">{text.schedule}</legend>
            {schedules.map((row, index) => (
              <div key={row.key} className="grid grid-cols-[1fr_1fr_1fr_auto] gap-2">
                <NativeSelect aria-label={`${text.weekday} ${index + 1}`} value={row.weekday}
                  onChange={(e) => setSchedules((all) => all.map((r) => (r.key === row.key ? { ...r, weekday: Number(e.target.value) } : r)))}>
                  {[1, 2, 3, 4, 5, 6, 7].map((d) => <option key={d} value={d}>{text.weekdays[d]}</option>)}
                </NativeSelect>
                <Input type="time" aria-label={`${text.start} ${index + 1}`} value={row.start} className="h-11 text-base"
                  onChange={(e) => setSchedules((all) => all.map((r) => (r.key === row.key ? { ...r, start: e.target.value } : r)))} />
                <Input type="time" aria-label={`${text.end} ${index + 1}`} value={row.end} className="h-11 text-base"
                  onChange={(e) => setSchedules((all) => all.map((r) => (r.key === row.key ? { ...r, end: e.target.value } : r)))} />
                <Button type="button" variant="ghost" size="icon" className="size-11" aria-label={`${common.remove} ${index + 1}`}
                  onClick={() => setSchedules((all) => all.filter((r) => r.key !== row.key))}>
                  <Trash2 aria-hidden />
                </Button>
              </div>
            ))}
            <Button type="button" variant="outline" className="h-11 self-start"
              onClick={() => setSchedules((all) => [...all, { key: crypto.randomUUID(), weekday: 1, start: "08:00", end: "09:00" }])}>
              <Plus aria-hidden />
              {text.addSchedule}
            </Button>
          </fieldset>

          {coordinatorOptions.length > 0 && (
            <fieldset className="flex flex-col gap-1">
              <legend className="mb-1 text-sm font-medium">{t(text.coordinators)}</legend>
              {coordinatorOptions.map((c) => (
                <label key={c.userId} className="flex min-h-11 items-center gap-3">
                  <input type="checkbox" className="size-5" checked={coordinators.includes(c.userId)}
                    onChange={(e) => setCoordinators((all) => e.target.checked ? [...all, c.userId] : all.filter((id) => id !== c.userId))} />
                  {c.fullName}
                </label>
              ))}
            </fieldset>
          )}

          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <DialogFooter>
            <Button type="button" variant="outline" className="h-11" onClick={onClose}>{common.cancel}</Button>
            <Button type="submit" className="h-11" loading={pending} disabled={!loadedCoordinators}>{pending ? common.saving : common.save}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
