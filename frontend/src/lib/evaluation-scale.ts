/** One grade of a scale, as stored in the evaluation model (task 075). */
export type GradeOption = { key: string; label: string; points: number; description?: string | null }

export type EvaluationModel = {
  competencyGrades: GradeOption[]
  attendanceBands: { minPercent: number; points: number }[]
  attitudes: string[]
  attitudeOptions: GradeOption[]
  phases: { phase: number; minPercent: number }[]
}

/** Same limits as the domain (`EvaluationModel.Validate`). */
export const SCALE_LIMITS = { minGrades: 2, maxGrades: 11, maxLabel: 60, maxDescription: 200, maxPoints: 1000 } as const

export type ScalePreset = { id: string; options: GradeOption[] }

export const grade = (key: string, label: string, points: number, description?: string): GradeOption =>
  ({ key, label, points, description })

/** Grades from `from` to `to` (both included), the label and the points being the number itself. */
export function numericScale(from: number, to: number): GradeOption[] {
  const [low, high] = from <= to ? [from, to] : [to, from]
  return Array.from({ length: high - low + 1 }, (_, i) => low + i).map((n) => grade(`N${n}`, String(n), n))
}

/** A key not used yet in the scale (keys are kept when a grade is renamed). */
export function newKey(options: GradeOption[]): string {
  let i = options.length + 1
  while (options.some((o) => o.key === `G${i}`)) i++
  return `G${i}`
}

export type ScaleProblem = "count" | "label" | "labelRepeated" | "points" | "description"

/** Problems that the API would refuse, checked before saving. */
export function scaleProblems(options: GradeOption[]): ScaleProblem[] {
  const problems = new Set<ScaleProblem>()
  if (options.length < SCALE_LIMITS.minGrades || options.length > SCALE_LIMITS.maxGrades) problems.add("count")
  const labels = options.map((o) => o.label.trim().toLocaleLowerCase("pt-BR"))
  if (labels.some((l) => !l || l.length > SCALE_LIMITS.maxLabel)) problems.add("label")
  if (new Set(labels).size !== labels.length) problems.add("labelRepeated")
  if (options.some((o) => !Number.isInteger(o.points) || o.points < 0 || o.points > SCALE_LIMITS.maxPoints)) problems.add("points")
  if (options.some((o) => (o.description ?? "").length > SCALE_LIMITS.maxDescription)) problems.add("description")
  return [...problems]
}

/** Cleans the rows before sending: trimmed texts, empty descriptions as null. */
export function normalizeScale(options: GradeOption[]): GradeOption[] {
  return options.map((o) => ({ key: o.key, label: o.label.trim(), points: o.points, description: o.description?.trim() || null }))
}
