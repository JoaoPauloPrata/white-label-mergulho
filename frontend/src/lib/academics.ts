/** DTOs of the academic API (levels, classes, students), as returned in camelCase. */

export type Audience = { id: string; name: string; order: number }

export type Competency = { id: string; name: string; category: string | null }

export type Level = {
  id: string
  name: string
  audienceId: string | null
  order: number
  isActive: boolean
  competencies: Competency[]
}

export type EvaluationPeriod = {
  id: string
  name: string
  startDate: string
  endDate: string
  isActive: boolean
  closedAt: string | null
}

export type Schedule = { weekday: number; start: string; end: string }

export type HoldingKind = "pendingDistribution" | "excluded" | "inactive"

export type ClassGroupItem = {
  id: string
  name: string
  levelName: string | null
  levelId: string | null
  teacherName: string | null
  teacherId: string | null
  capacity: number | null
  location: string | null
  audienceId: string | null
  isActive: boolean
  holding: HoldingKind | null
  activeEnrollments: number
  hasSpecialAttention: boolean
  schedules: Schedule[]
}

export type ClassGroupDetail = {
  id: string
  name: string
  levelId: string | null
  teacherId: string | null
  capacity: number | null
  location: string | null
  audienceId: string | null
  isActive: boolean
  holding: HoldingKind | null
  schedules: Schedule[]
  coordinatorIds: string[]
}

export type StaffOption = { userId: string; fullName: string; role: string }

export type StudentClass = { classGroupId: string; name: string; holding: HoldingKind | null; renewalInDays: number | null }

export type StudentListItem = {
  id: string
  fullName: string
  birthDate: string | null
  levelId: string | null
  levelName: string | null
  isActive: boolean
  specialAttention: boolean
  classes: StudentClass[]
}

export type StudentPage = { items: StudentListItem[]; total: number; page: number; pageSize: number }

export type EnrollmentHistory = {
  id: string
  classGroupId: string
  className: string
  holding: HoldingKind | null
  isActive: boolean
  startedAt: string
  endedAt: string | null
  renewalDate: string | null
}

export type StudentProfile = {
  id: string
  fullName: string
  birthDate: string | null
  gender: "female" | "male" | "other" | null
  levelId: string | null
  levelName: string | null
  isActive: boolean
  inactiveSince: string | null
  deletesAt: string | null
  specialAttention: boolean
  guardian: { name: string; phone: string | null; email: string | null } | null
  enrollments: EnrollmentHistory[]
}

/** "08:00:00" → "08:00". Wall-clock time: never parsed as a Date (no time zone shift). */
export function formatTime(value: string): string {
  return value.slice(0, 5)
}

export const dateFormat = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short" })

/** "2026-03-01" (calendar date) → "01/03/2026" without passing through a time zone. */
export function formatDate(value: string): string {
  const [year, month, day] = value.slice(0, 10).split("-")
  return `${day}/${month}/${year}`
}

export function ageFrom(birthDate: string, today = new Date()): number {
  const [y, m, d] = birthDate.split("-").map(Number)
  let age = today.getFullYear() - y
  if (today.getMonth() + 1 < m || (today.getMonth() + 1 === m && today.getDate() < d)) age--
  return age
}
