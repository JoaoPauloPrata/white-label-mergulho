"use client"

import { ArrowDown, ArrowUp, Check, Plus, Trash2 } from "lucide-react"
import { useId, useState } from "react"
import { toast } from "sonner"
import { useText } from "@/components/branding-provider"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { createBrowserApiClient } from "@/lib/api/browser"
import {
  newKey, normalizeScale, numericScale, SCALE_LIMITS, scaleProblems,
  type EvaluationModel, type GradeOption, type ScalePreset,
} from "@/lib/evaluation-scale"
import { useAction } from "@/lib/use-action"
import { cn } from "@/lib/utils"
import { ATTITUDE_PRESETS, COMPETENCY_PRESETS, scaleMessages as text } from "@/messages/evaluation-scale.pt-BR"

/**
 * Editor of the grading scales of the evaluation model (task 075): competencies and attitudes, from a ready-made
 * preset or built grade by grade. The rest of the model (attendance bands, phases) is sent back unchanged.
 */
export function EvaluationScaleEditor({ model }: { model: EvaluationModel }) {
  const t = useText()
  const { run, pending } = useAction()
  const [competencies, setCompetencies] = useState(model.competencyGrades)
  const [attitudes, setAttitudes] = useState(model.attitudeOptions)

  const dirty = JSON.stringify(normalizeScale(competencies)) !== JSON.stringify(normalizeScale(model.competencyGrades))
    || JSON.stringify(normalizeScale(attitudes)) !== JSON.stringify(normalizeScale(model.attitudeOptions))
  const invalid = scaleProblems(competencies).length > 0 || scaleProblems(attitudes).length > 0

  async function save() {
    const body = { ...model, competencyGrades: normalizeScale(competencies), attitudeOptions: normalizeScale(attitudes) }
    await run(() => createBrowserApiClient().put("/api/evaluation-model", body), text.saved)
  }

  function discard() {
    setCompetencies(model.competencyGrades)
    setAttitudes(model.attitudeOptions)
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle><h2 className="font-heading text-lg font-semibold">{t(text.title)}</h2></CardTitle>
        <CardDescription>{t(text.description)}</CardDescription>
      </CardHeader>
      <CardContent className="flex flex-col gap-8">
        <ScaleEditor title={t(text.competencies)} help={t(text.competenciesHelp)} presets={COMPETENCY_PRESETS}
          value={competencies} onChange={setCompetencies} />
        <hr className="border-border" />
        <ScaleEditor title={text.attitudes} help={text.attitudesHelp} presets={ATTITUDE_PRESETS}
          value={attitudes} onChange={setAttitudes} />

        <div className="flex flex-col gap-3 border-t pt-4">
          <p className="text-sm text-muted-foreground">{t(text.appliesTo)}</p>
          <div className="flex flex-wrap items-center gap-2">
            <Button className="h-11" loading={pending} disabled={invalid || !dirty} onClick={save}>
              {pending ? text.saving : text.save}
            </Button>
            <Button variant="outline" className="h-11" disabled={pending || !dirty} onClick={discard}>{text.discard}</Button>
            {dirty && <Badge variant="secondary">{text.unsaved}</Badge>}
          </div>
        </div>
      </CardContent>
    </Card>
  )
}

function ScaleEditor({ title, help, presets, value, onChange }: {
  title: string
  help: string
  presets: ScalePreset[]
  value: GradeOption[]
  onChange: (options: GradeOption[]) => void
}) {
  const t = useText()
  const id = useId()
  const problems = scaleProblems(value)
  const update = (index: number, patch: Partial<GradeOption>) =>
    onChange(value.map((o, i) => (i === index ? { ...o, ...patch } : o)))
  const move = (index: number, delta: number) => {
    const next = [...value]
    const [item] = next.splice(index, 1)
    next.splice(index + delta, 0, item)
    onChange(next)
  }
  const apply = (preset: ScalePreset) => {
    onChange(preset.options.map((o) => ({ ...o })))
    toast.info(t(text.presetApplied, { name: text.presets[preset.id]?.name ?? preset.id }))
  }
  const activePreset = presets.find((preset) => sameScale(preset.options, value))

  return (
    <section className="flex min-w-0 flex-col gap-5" aria-labelledby={`${id}-title`}>
      <div className="flex flex-col gap-1">
        <h3 id={`${id}-title`} className="font-heading text-base font-semibold">{title}</h3>
        <p className="text-sm text-muted-foreground">{help}</p>
      </div>

      <div className="flex flex-col gap-2">
        <h4 className="text-sm font-medium">{text.presetsTitle}</h4>
        <p className="text-sm" aria-live="polite">
          <span className="text-muted-foreground">{text.currentScale} </span>
          <strong className="font-semibold">
            {activePreset ? text.presets[activePreset.id]?.name : text.customScale}
          </strong>
        </p>
        <ul className="grid gap-2 sm:grid-cols-2 xl:grid-cols-4">
          {presets.map((preset) => {
            const active = preset === activePreset
            return (
              <li key={preset.id}>
                <button type="button" aria-pressed={active} onClick={() => apply(preset)}
                  className={cn("relative flex size-full min-h-11 cursor-pointer flex-col items-start gap-1 rounded-xl border-2 bg-card p-3 pr-11 text-left",
                    "transition-colors hover:border-primary/60 hover:bg-muted/50 focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none",
                    active ? "border-primary bg-primary/10 shadow-sm hover:border-primary hover:bg-primary/10" : "border-border")}>
                  <span aria-hidden className={cn("absolute top-3 right-3 flex size-5 items-center justify-center rounded-md border-2 transition-colors",
                    active ? "border-primary bg-primary text-primary-foreground" : "border-muted-foreground/40 bg-card")}>
                    {active && <Check className="size-3.5" strokeWidth={3} />}
                  </span>
                  <span className="text-sm font-medium">{text.presets[preset.id]?.name}</span>
                  <span className="text-xs text-muted-foreground">{text.presets[preset.id]?.help}</span>
                  <span className="mt-1 line-clamp-1 text-xs text-muted-foreground/90">
                    {preset.options.map((o) => o.label).join(" · ")}
                  </span>
                  {active && (
                    <span className="mt-1 inline-flex items-center gap-1 rounded-full bg-primary px-2 py-0.5 text-xs font-semibold text-primary-foreground">
                      <Check aria-hidden className="size-3" strokeWidth={3} />
                      {text.selected}
                    </span>
                  )}
                </button>
              </li>
            )
          })}
        </ul>
        <NumericGenerator onApply={(from, to) => onChange(numericScale(from, to))} />
      </div>

      <div className="flex flex-col gap-2">
        <h4 className="text-sm font-medium">{text.gradesTitle}</h4>
        <ol className="flex flex-col gap-3">
          {value.map((option, index) => {
            const name = option.label || String(index + 1)
            return (
              <li key={option.key} className="grid gap-2 rounded-xl border p-3 sm:grid-cols-[minmax(0,1fr)_6rem_auto] sm:items-end">
                <div className="flex min-w-0 flex-col gap-1">
                  <label htmlFor={`${id}-${option.key}-label`} className="text-xs font-medium text-muted-foreground">
                    {text.label} {index + 1}
                  </label>
                  <Input id={`${id}-${option.key}-label`} value={option.label} maxLength={SCALE_LIMITS.maxLabel}
                    aria-invalid={!option.label.trim() || undefined}
                    onChange={(e) => update(index, { label: e.target.value })} className="h-11 text-base" />
                </div>
                <div className="flex flex-col gap-1">
                  <label htmlFor={`${id}-${option.key}-points`} className="text-xs font-medium text-muted-foreground">{text.points}</label>
                  <Input id={`${id}-${option.key}-points`} type="number" inputMode="numeric" min={0} max={SCALE_LIMITS.maxPoints}
                    step={1} value={Number.isNaN(option.points) ? "" : option.points}
                    onChange={(e) => update(index, { points: e.target.valueAsNumber })} className="h-11 text-base tabular-nums" />
                </div>
                <div className="flex items-end gap-1 max-sm:row-start-1 max-sm:justify-end sm:row-span-2 sm:self-center">
                  <Button type="button" variant="ghost" size="icon" className="size-11" disabled={index === 0}
                    aria-label={t(text.moveUp, { name })} onClick={() => move(index, -1)}>
                    <ArrowUp aria-hidden />
                  </Button>
                  <Button type="button" variant="ghost" size="icon" className="size-11" disabled={index === value.length - 1}
                    aria-label={t(text.moveDown, { name })} onClick={() => move(index, 1)}>
                    <ArrowDown aria-hidden />
                  </Button>
                  <Button type="button" variant="ghost" size="icon" className="size-11" disabled={value.length <= SCALE_LIMITS.minGrades}
                    aria-label={t(text.removeGrade, { name })} onClick={() => onChange(value.filter((_, i) => i !== index))}>
                    <Trash2 aria-hidden />
                  </Button>
                </div>
                <div className="flex min-w-0 flex-col gap-1 sm:col-span-2">
                  <label htmlFor={`${id}-${option.key}-description`} className="text-xs font-medium text-muted-foreground">
                    {text.descriptionLabel}
                  </label>
                  <Input id={`${id}-${option.key}-description`} value={option.description ?? ""} maxLength={SCALE_LIMITS.maxDescription}
                    placeholder={text.descriptionPlaceholder}
                    onChange={(e) => update(index, { description: e.target.value })} className="h-11 text-base" />
                </div>
              </li>
            )
          })}
        </ol>
        <Button type="button" variant="outline" className="h-11 self-start" disabled={value.length >= SCALE_LIMITS.maxGrades}
          onClick={() => onChange([...value, { key: newKey(value), label: "", points: (value.at(-1)?.points ?? 0) + 1 }])}>
          <Plus aria-hidden />
          {text.addGrade}
        </Button>
        {problems.length > 0 && (
          <ul role="alert" className="flex flex-col gap-1 text-sm text-destructive">
            {problems.map((p) => <li key={p}>{text.problems[p]}</li>)}
          </ul>
        )}
      </div>

      <ScalePreview options={value} />
    </section>
  )
}

/** Generates a numeric scale (e.g. 0 to 10, 1 to 5), at most 11 grades. */
function NumericGenerator({ onApply }: { onApply: (from: number, to: number) => void }) {
  const id = useId()
  const [from, setFrom] = useState(0)
  const [to, setTo] = useState(10)
  const valid = Number.isInteger(from) && Number.isInteger(to) && from >= 0 && to <= SCALE_LIMITS.maxPoints
    && to > from && to - from < SCALE_LIMITS.maxGrades

  return (
    <fieldset className="flex flex-wrap items-end gap-2 rounded-xl border border-dashed p-3">
      <legend className="px-1 text-sm font-medium">{text.numericTitle}</legend>
      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-from`} className="text-xs font-medium text-muted-foreground">{text.numericFrom}</label>
        <Input id={`${id}-from`} type="number" inputMode="numeric" min={0} value={Number.isNaN(from) ? "" : from}
          onChange={(e) => setFrom(e.target.valueAsNumber)} className="h-11 w-20 text-base tabular-nums" />
      </div>
      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-to`} className="text-xs font-medium text-muted-foreground">{text.numericTo}</label>
        <Input id={`${id}-to`} type="number" inputMode="numeric" min={1} value={Number.isNaN(to) ? "" : to}
          onChange={(e) => setTo(e.target.valueAsNumber)} className="h-11 w-20 text-base tabular-nums" />
      </div>
      <Button type="button" variant="outline" className="h-11" disabled={!valid} onClick={() => onApply(from, to)}>
        {text.numericApply}
      </Button>
      {!valid && <p className="basis-full text-xs text-destructive">{text.problems.count}</p>}
    </fieldset>
  )
}

/** The grades as the evaluator sees them on the sheet, with the description of the selected one. */
function ScalePreview({ options }: { options: GradeOption[] }) {
  const id = useId()
  const [selected, setSelected] = useState<string | null>(null)
  const description = options.find((o) => o.key === selected)?.description

  return (
    <div className="flex flex-col gap-2 rounded-xl bg-muted/60 p-4">
      <h4 className="text-sm font-medium">{text.preview}</h4>
      <fieldset className="flex flex-col gap-2">
        <legend className="mb-1 text-sm text-muted-foreground">{text.previewItem}</legend>
        <div className="flex flex-wrap gap-2">
          {options.map((o) => (
            <label key={o.key} title={o.description ?? undefined}
              className={cn("flex min-h-11 cursor-pointer items-center gap-2 rounded-md border bg-card px-3 text-sm",
                "has-checked:border-primary has-checked:bg-primary has-checked:text-primary-foreground has-focus-visible:ring-2 has-focus-visible:ring-ring")}>
              <input type="radio" className="sr-only" name={`${id}-preview`} value={o.key} checked={selected === o.key}
                onChange={() => setSelected(o.key)} />
              {o.label || "—"}
              {o.label.trim() !== String(o.points) && <span className="tabular-nums opacity-80">({o.points})</span>}
            </label>
          ))}
        </div>
        <p className="min-h-5 text-sm text-muted-foreground" aria-live="polite">{description ?? ""}</p>
      </fieldset>
    </div>
  )
}

function sameScale(a: GradeOption[], b: GradeOption[]) {
  return a.length === b.length && a.every((o, i) => o.label === b[i].label && o.points === b[i].points)
}
