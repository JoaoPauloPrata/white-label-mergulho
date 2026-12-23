"use client"

import { ArrowLeft } from "lucide-react"
import Link from "next/link"
import { useMemo, useState } from "react"
import { useText } from "@/components/branding-provider"
import { FormField } from "@/components/form-field"
import { useSchoolApi } from "@/components/shell/school-context"
import { EvaluationStatusBadge } from "@/components/evaluation-status-badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { Textarea } from "@/components/ui/textarea"
import { cn } from "@/lib/utils"
import { useAction } from "@/lib/use-action"
import { toast } from "sonner"
import { academicMessages } from "@/messages/academics.pt-BR"
import { evaluationMessages } from "@/messages/evaluations.pt-BR"
import type { EvaluationStatus } from "../evaluations-view"

type Option = { key: string; label: string; points: number; description?: string | null }

export type Evaluation = {
  id: string
  studentId: string
  studentName: string
  levelName: string | null
  periodName: string
  evaluatorId: string
  evaluatorName: string | null
  status: Exclude<EvaluationStatus, "notEvaluated">
  model: {
    competencyGrades: Option[]
    attendanceBands: { minPercent: number; points: number }[]
    attitudes: string[]
    attitudeOptions: Option[]
  }
  competencies: { competencyId: string; name: string; grade: string | null; points: number }[]
  attitudes: { name: string; option: string | null; points: number }[]
  lessons: number
  attended: number
  attendancePoints: number
  totalPoints: number
  maxPoints: number
  percent: number
  phase: number
  topPhase: number
  notes: string | null
  reviewerName: string | null
  reviewerNotes: string | null
  pendingPromotion: boolean
}

const text = evaluationMessages.sheet

/** Points preview while filling; the API recomputes everything on save (the browser only sends grades). */
function preview(e: Evaluation, grades: Record<string, string | null>, attitudes: (string | null)[]) {
  const pts = (options: Option[], key: string | null) => options.find((o) => o.key === key)?.points ?? 0
  const total = e.competencies.reduce((sum, c) => sum + pts(e.model.competencyGrades, grades[c.competencyId] ?? null), 0)
    + e.attendancePoints + attitudes.reduce((sum, a) => sum + pts(e.model.attitudeOptions, a), 0)
  return { total, percent: e.maxPoints ? Math.round((total * 100) / e.maxPoints) : 0 }
}

export function EvaluationSheet({ evaluation: e, isAuthor, canApprove, canPromote }: {
  evaluation: Evaluation
  isAuthor: boolean
  canApprove: boolean
  canPromote: boolean
}) {
  const t = useText()
  const api = useSchoolApi()
  const { run, pending, isPending } = useAction()
  const editable = isAuthor && (e.status === "draft" || e.status === "rejected")
  const [grades, setGrades] = useState<Record<string, string | null>>(() =>
    Object.fromEntries(e.competencies.map((c) => [c.competencyId, c.grade])))
  const [attitudes, setAttitudes] = useState<(string | null)[]>(() => e.attitudes.map((a) => a.option))
  const [notes, setNotes] = useState(e.notes ?? "")
  const [reason, setReason] = useState("")
  const live = useMemo(() => preview(e, grades, attitudes), [e, grades, attitudes])

  const body = () => ({ competencyGrades: grades, attitudeOptions: attitudes, notes })
  const save = () => run(() => api.put(`/api/evaluations/${e.id}`, body()), text.saved, "save")
  const submit = async () => {
    if (await run(() => api.put(`/api/evaluations/${e.id}`, body()), undefined, "submit") !== undefined)
      await run(() => api.post(`/api/evaluations/${e.id}/submit`), t(text.submitted), "submit")
  }

  return (
    <div className="flex min-w-0 flex-col gap-6 pb-24">
      <Link href="/evaluations" className="inline-flex min-h-11 items-center gap-2 self-start text-sm underline underline-offset-4">
        <ArrowLeft aria-hidden className="size-4" />
        {t(text.back)}
      </Link>
      <header className="flex flex-col gap-2">
        <h1 className="font-heading text-2xl font-semibold tracking-tight text-balance sm:text-3xl">
          {t(text.title, { name: e.studentName })}
        </h1>
        <p className="text-base text-muted-foreground">
          {t(text.subtitle, { period: e.periodName, level: e.levelName ?? t(academicMessages.level.none) })}
          {e.evaluatorName && ` · ${t(text.evaluator, { name: e.evaluatorName })}`}
        </p>
        <EvaluationStatusBadge status={e.status} className="self-start" />
        {e.status === "rejected" && e.reviewerNotes && (
          <p role="alert" className="rounded-md border border-destructive/50 p-3 text-sm">
            {t(text.rejectedBy, { name: e.reviewerName ?? "", reason: e.reviewerNotes })}
          </p>
        )}
        {!editable && isAuthor === false && e.status === "draft" && <p className="text-sm text-muted-foreground">{t(text.readOnly)}</p>}
      </header>

      <Card>
        <CardHeader><CardTitle><h2>{t(text.competencies)}</h2></CardTitle></CardHeader>
        <CardContent className="flex flex-col gap-4">
          {e.competencies.length === 0 && <p className="text-sm text-muted-foreground">{t(text.noCompetencies)}</p>}
          {e.competencies.map((c) => (
            <OptionRow key={c.competencyId} label={c.name} options={e.model.competencyGrades} value={grades[c.competencyId] ?? null}
              disabled={!editable} onChange={(v) => setGrades((g) => ({ ...g, [c.competencyId]: v }))} />
          ))}
        </CardContent>
      </Card>

      <div className="grid min-w-0 gap-6 lg:grid-cols-2">
        <Card>
          <CardHeader><CardTitle><h2>{text.attitudes}</h2></CardTitle></CardHeader>
          <CardContent className="flex flex-col gap-4">
            {e.attitudes.map((a, i) => (
              <OptionRow key={a.name} label={a.name} options={e.model.attitudeOptions} value={attitudes[i] ?? null}
                disabled={!editable} onChange={(v) => setAttitudes((all) => all.map((x, j) => (j === i ? v : x)))} />
            ))}
          </CardContent>
        </Card>
        <Card>
          <CardHeader><CardTitle><h2>{text.attendance}</h2></CardTitle></CardHeader>
          <CardContent className="flex flex-col gap-3 text-sm">
            <p>{e.lessons === 0 ? t(text.attendanceNone)
              : t(text.attendanceValue, { attended: String(e.attended), lessons: String(e.lessons), points: String(e.attendancePoints) })}</p>
            <div className="rounded-md bg-muted p-3">
              <p className="font-medium">{text.total}</p>
              <p className="text-lg tabular-nums" aria-live="polite">
                {t(text.totalValue, {
                  total: String(editable ? live.total : e.totalPoints), max: String(e.maxPoints),
                  percent: String(editable ? live.percent : e.percent),
                })}
              </p>
              {!editable && <p className="tabular-nums">{t(text.phase, { phase: String(e.phase), top: String(e.topPhase) })}</p>}
            </div>
          </CardContent>
        </Card>
      </div>

      <Card>
        <CardHeader><CardTitle><h2>{text.notes}</h2></CardTitle></CardHeader>
        <CardContent>
          {editable ? (
            <Textarea aria-label={text.notes} value={notes} maxLength={4000} onChange={(ev) => setNotes(ev.target.value)} className="min-h-28 text-base" />
          ) : (
            <p className="text-sm whitespace-pre-wrap">{e.notes ?? "—"}</p>
          )}
        </CardContent>
      </Card>

      {editable && (
        <div className="flex flex-wrap gap-2">
          <Button variant="outline" className="h-11" loading={isPending("save")} disabled={pending} onClick={save}>{text.save}</Button>
          <Button className="h-11" loading={isPending("submit")} disabled={pending} onClick={submit}>{text.submit}</Button>
        </div>
      )}

      {e.status === "submitted" && (canApprove || isAuthor) && (
        <Card>
          <CardContent className="flex flex-col gap-3">
            <Button className="h-11 self-start" loading={isPending("approve")} disabled={pending}
              onClick={() => run(() => api.post(`/api/evaluations/${e.id}/approve`, {}), t(text.approved), "approve")}>
              {text.approve}
            </Button>
            <FormField id="reject-reason" label={text.rejectReason} help={t(text.rejectHelp)}>
              {(p) => <Textarea {...p} value={reason} maxLength={2000} onChange={(ev) => setReason(ev.target.value)} className="text-base" />}
            </FormField>
            <Button variant="outline" className="h-11 self-start" loading={isPending("reject")} disabled={pending || !reason.trim()}
              onClick={() => run(() => api.post(`/api/evaluations/${e.id}/reject`, { reason }), t(text.rejected), "reject")}>
              {text.reject}
            </Button>
          </CardContent>
        </Card>
      )}

      {e.status === "approved" && e.pendingPromotion && (
        <Card>
          <CardContent className="flex flex-col gap-3">
            <p className="text-sm">{t(text.pendingPromotion)}</p>
            {canPromote && (
              <div className="flex flex-wrap gap-2">
                <Button className="h-11" loading={isPending("promote")} disabled={pending}
                  onClick={() => run(() => api.post(`/api/evaluations/${e.id}/promotion`, { promote: true }), t(text.promoted), "promote")}>
                  {t(text.promote)}
                </Button>
                <Button variant="outline" className="h-11" loading={isPending("keep")} disabled={pending}
                  onClick={() => run(() => api.post(`/api/evaluations/${e.id}/promotion`, { promote: false }), t(text.kept), "keep")}>
                  {t(text.keep)}
                </Button>
              </div>
            )}
          </CardContent>
        </Card>
      )}

      {(e.status === "submitted" || e.status === "approved" || e.status === "completed") && (
        <Button variant="outline" className="h-11 self-start" loading={isPending("pdf")} disabled={pending} onClick={async () => {
          const link = await run(() => api.post<{ url: string }>(`/api/evaluations/${e.id}/pdf`), undefined, "pdf")
          if (link) window.open(link.url, "_blank", "noopener")
          else toast.error("Não foi possível gerar o PDF.")
        }}>
          Baixar PDF
        </Button>
      )}

      {e.reviewerName && e.status !== "rejected" && (
        <p className="text-sm text-muted-foreground">{t(text.reviewedBy, { name: e.reviewerName })}</p>
      )}
    </div>
  )
}

function OptionRow({ label, options, value, disabled, onChange }: {
  label: string
  options: Option[]
  value: string | null
  disabled: boolean
  onChange: (value: string) => void
}) {
  const description = options.find((o) => o.key === value)?.description
  return (
    <fieldset className="flex flex-col gap-2">
      <legend className="mb-1 text-sm font-medium">{label}</legend>
      <div className="flex flex-wrap gap-2">
        {options.map((o) => (
          <label key={o.key} title={o.description ?? undefined} className={cn("flex min-h-11 cursor-pointer items-center gap-2 rounded-md border px-3 text-sm",
            "has-checked:border-primary has-checked:bg-primary has-checked:text-primary-foreground has-focus-visible:ring-2 has-focus-visible:ring-ring",
            disabled && "cursor-default opacity-80")}>
            <input type="radio" className="sr-only" name={label} value={o.key} checked={value === o.key} disabled={disabled}
              onChange={() => onChange(o.key)} />
            {o.label}
            {/* A numeric scale already shows the points as the label. */}
            {o.label.trim() !== String(o.points) && <span className="tabular-nums opacity-80">({o.points})</span>}
          </label>
        ))}
      </div>
      {description && <p className="text-sm text-muted-foreground">{description}</p>}
    </fieldset>
  )
}
