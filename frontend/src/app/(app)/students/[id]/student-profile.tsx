"use client"

import { ArrowLeft, HeartHandshake } from "lucide-react"
import Link from "next/link"
import { useState } from "react"
import { useText } from "@/components/branding-provider"
import { FormField } from "@/components/form-field"
import { LevelBadge } from "@/components/level-badge"
import { NativeSelect } from "@/components/native-select"
import { useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { ageFrom, dateFormat, formatDate, type ClassGroupItem, type Level, type StudentProfile } from "@/lib/academics"
import { useAction } from "@/lib/use-action"
import { academicMessages } from "@/messages/academics.pt-BR"
import { evaluationMessages } from "@/messages/evaluations.pt-BR"
import { StudentDialog } from "../student-dialog"

const text = academicMessages.students
const common = academicMessages.common

export type EvaluationSummary = {
  id: string
  periodName: string
  levelName: string | null
  status: string
  percent: number
  phase: number
  updatedAt: string
}

type ClassAction = { kind: "enroll" | "move" | "reactivate"; from?: string }

export function StudentProfileView({ student, classes, levels, canManage, evaluations }: {
  student: StudentProfile
  classes: ClassGroupItem[]
  levels: Level[]
  canManage: boolean
  evaluations: EvaluationSummary[]
}) {
  const t = useText()
  const api = useSchoolApi()
  const { run, pending, isPending } = useAction()
  const [editing, setEditing] = useState(false)
  const [classAction, setClassAction] = useState<ClassAction | null>(null)
  const [deactivating, setDeactivating] = useState(false)
  const active = student.enrollments.filter((e) => e.isActive)
  const past = student.enrollments.filter((e) => !e.isActive)

  return (
    <div className="flex min-w-0 flex-col gap-6">
      <Link href="/students" className="inline-flex min-h-11 items-center gap-2 self-start text-sm underline underline-offset-4">
        <ArrowLeft aria-hidden className="size-4" />
        {t(text.back)}
      </Link>

      <header className="flex min-w-0 flex-wrap items-start justify-between gap-4">
        <div className="flex min-w-0 flex-col gap-2">
          <h1 className="flex items-center gap-2 font-heading text-2xl font-semibold tracking-tight text-balance sm:text-3xl">
            {student.fullName}
            {student.specialAttention && <HeartHandshake aria-label={text.specialAttention} className="size-6 shrink-0 text-primary" />}
          </h1>
          <div className="flex flex-wrap gap-2">
            <LevelBadge name={student.levelName} />
            {!student.isActive && <Badge variant="secondary">{text.statusInactive}</Badge>}
            {!student.isActive && student.deletesAt && (
              <Badge variant="outline">Exclusão automática em {dateFormat.format(new Date(student.deletesAt))}</Badge>
            )}
          </div>
        </div>
        {canManage && (
          <div className="flex flex-wrap gap-2">
            <Button variant="outline" className="h-11" onClick={() => setEditing(true)}>{text.edit}</Button>
            {student.isActive ? (
              <>
                <Button variant="outline" className="h-11" onClick={() => setClassAction({ kind: "enroll" })}>{t(text.enroll)}</Button>
                <Button variant="ghost" className="h-11" onClick={() => setDeactivating(true)}>{t(text.deactivate)}</Button>
              </>
            ) : (
              <Button className="h-11" onClick={() => setClassAction({ kind: "reactivate" })}>{t(text.reactivate)}</Button>
            )}
          </div>
        )}
      </header>

      <div className="grid min-w-0 gap-6 lg:grid-cols-2">
        <Card>
          <CardHeader><CardTitle><h2>{text.personal}</h2></CardTitle></CardHeader>
          <CardContent>
            <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
              <dt className="text-muted-foreground">{text.birthDate}</dt>
              <dd>{student.birthDate ? `${formatDate(student.birthDate)} (${t(text.age, { years: String(ageFrom(student.birthDate)) })})` : "—"}</dd>
              <dt className="text-muted-foreground">{text.gender}</dt>
              <dd>{student.gender ? text.genders[student.gender] : text.noGender}</dd>
              <dt className="text-muted-foreground">{t(text.guardian)}</dt>
              <dd className="min-w-0">
                {student.guardian ? (
                  <span className="flex flex-col">
                    <span>{student.guardian.name}</span>
                    {student.guardian.phone && <a className="underline underline-offset-4" href={`tel:${student.guardian.phone}`}>{student.guardian.phone}</a>}
                    {student.guardian.email && <a className="truncate underline underline-offset-4" href={`mailto:${student.guardian.email}`}>{student.guardian.email}</a>}
                  </span>
                ) : (
                  <span className="text-muted-foreground">{t(text.hiddenGuardian)}</span>
                )}
              </dd>
            </dl>
          </CardContent>
        </Card>

        <Card>
          <CardHeader><CardTitle><h2>{t(text.classes)}</h2></CardTitle></CardHeader>
          <CardContent>
            <ul className="flex flex-col gap-2">
              {active.map((e) => (
                <li key={e.id} className="flex min-h-11 flex-wrap items-center gap-2">
                  <span className="min-w-0 flex-1 truncate font-medium">{e.className}</span>
                  <span className="text-sm text-muted-foreground">{t(text.since, { date: dateFormat.format(new Date(e.startedAt)) })}</span>
                  {canManage && !e.holding ? (
                    <label className="flex items-center gap-2 text-sm">
                      Rematrícula
                      <input type="date" defaultValue={e.renewalDate ?? ""} aria-label={`Rematrícula: ${e.className}`}
                        className="h-11 rounded-md border border-input bg-background px-2 text-base"
                        onChange={(ev) => run(() => api.put(`/api/students/${student.id}/enrollments/${e.id}/renewal`,
                          { date: ev.target.value || null }), text.done)} />
                    </label>
                  ) : e.renewalDate ? (
                    <span className="text-sm text-muted-foreground">Rematrícula {dateFormat.format(new Date(`${e.renewalDate}T12:00:00`))}</span>
                  ) : null}
                  {canManage && (
                    <span className="flex gap-1">
                      <Button variant="outline" className="h-11" onClick={() => setClassAction({ kind: "move", from: e.classGroupId })}>
                        {t(text.move)}<span className="sr-only">: {e.className}</span>
                      </Button>
                      {!e.holding && (
                        <Button variant="ghost" className="h-11" loading={isPending(`unenroll:${e.classGroupId}`)} disabled={pending}
                          onClick={() => run(() => api.post(`/api/students/${student.id}/unenroll`, { classGroupId: e.classGroupId }), text.done, `unenroll:${e.classGroupId}`)}>
                          {t(text.unenroll)}<span className="sr-only">: {e.className}</span>
                        </Button>
                      )}
                    </span>
                  )}
                </li>
              ))}
            </ul>
          </CardContent>
        </Card>

        {evaluations.length > 0 && (
          <Card className="lg:col-span-2">
            <CardHeader><CardTitle><h2>{t("{Terms:evaluation}")}</h2></CardTitle></CardHeader>
            <CardContent>
              <ul className="flex flex-col gap-1 text-sm">
                {evaluations.map((ev) => (
                  <li key={ev.id}>
                    <Link href={`/evaluations/${ev.id}`} className="flex min-h-11 flex-wrap items-center justify-between gap-2 border-b py-2 hover:bg-muted/50">
                      <span>{ev.periodName}{ev.levelName ? ` · ${ev.levelName}` : ""}</span>
                      <span className="tabular-nums text-muted-foreground">{ev.percent}% · {t(evaluationMessages.phase, { phase: String(ev.phase) })}</span>
                    </Link>
                  </li>
                ))}
              </ul>
            </CardContent>
          </Card>
        )}

        {past.length > 0 && (
          <Card className="lg:col-span-2">
            <CardHeader><CardTitle><h2>{t(text.history)}</h2></CardTitle></CardHeader>
            <CardContent>
              <ul className="flex flex-col gap-1 text-sm">
                {past.map((e) => (
                  <li key={e.id} className="flex flex-wrap justify-between gap-2 border-b py-2 last:border-0">
                    <span>{e.className}</span>
                    <span className="text-muted-foreground tabular-nums">
                      {t(text.period, { from: dateFormat.format(new Date(e.startedAt)), to: dateFormat.format(new Date(e.endedAt!)) })}
                    </span>
                  </li>
                ))}
              </ul>
            </CardContent>
          </Card>
        )}
      </div>

      {editing && <StudentDialog classes={classes} levels={levels} student={student} onClose={() => setEditing(false)} />}

      {classAction && (
        <ClassActionDialog action={classAction} student={student} classes={classes} levels={levels} onClose={() => setClassAction(null)} />
      )}

      <Dialog open={deactivating} onOpenChange={setDeactivating}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t(text.deactivate)}</DialogTitle>
            <DialogDescription>{t(text.deactivateConfirm, { name: student.fullName })}</DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="outline" className="h-11" onClick={() => setDeactivating(false)}>{common.cancel}</Button>
            <Button variant="destructive" className="h-11" loading={isPending("deactivate")} disabled={pending} onClick={async () => {
              if (await run(() => api.post(`/api/students/${student.id}/deactivate`), text.done, "deactivate") !== undefined) setDeactivating(false)
            }}>{t(text.deactivate)}</Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  )
}

function ClassActionDialog({ action, student, classes, levels, onClose }: {
  action: ClassAction
  student: StudentProfile
  classes: ClassGroupItem[]
  levels: Level[]
  onClose: () => void
}) {
  const t = useText()
  const api = useSchoolApi()
  const { run, pending, error } = useAction()
  const current = new Set(student.enrollments.filter((e) => e.isActive).map((e) => e.classGroupId))
  const options = classes.filter((c) => c.isActive && !current.has(c.id) && c.holding !== "inactive")
  const [to, setTo] = useState(options.find((c) => !c.holding)?.id ?? options[0]?.id ?? "")
  const [level, setLevel] = useState("")
  const target = classes.find((c) => c.id === to)
  const asksLevel = !student.levelId && !!target && !target.holding

  async function confirm() {
    const levelId = level || null
    const call = action.kind === "move"
      ? () => api.post(`/api/students/${student.id}/move`, { fromClassGroupId: action.from, toClassGroupId: to, levelId })
      : action.kind === "reactivate"
        ? () => api.post(`/api/students/${student.id}/reactivate`, { classGroupId: to, levelId })
        : () => api.post(`/api/students/${student.id}/enroll`, { classGroupId: to, levelId })
    if (await run(call, text.done) !== undefined) onClose()
  }

  const title = action.kind === "move" ? text.move : action.kind === "reactivate" ? text.reactivate : text.enroll

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t(title)}</DialogTitle>
          <DialogDescription>{student.fullName}</DialogDescription>
        </DialogHeader>
        <div className="flex flex-col gap-4">
          <FormField id="target-class" label={t(text.moveTo)}>
            {(p) => (
              <NativeSelect {...p} value={to} onChange={(e) => setTo(e.target.value)}>
                {options.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
              </NativeSelect>
            )}
          </FormField>
          {asksLevel && (
            <FormField id="target-level" label={t(text.chooseLevel)} help={t(text.chooseLevelHelp)}>
              {(p) => (
                <NativeSelect {...p} value={level} onChange={(e) => setLevel(e.target.value)}>
                  <option value="">—</option>
                  {levels.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}
                </NativeSelect>
              )}
            </FormField>
          )}
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
        </div>
        <DialogFooter>
          <Button variant="outline" className="h-11" onClick={onClose}>{common.cancel}</Button>
          <Button className="h-11" loading={pending} disabled={!to} onClick={confirm}>{pending ? common.saving : t(title)}</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
