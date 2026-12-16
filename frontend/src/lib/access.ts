import "server-only"
import { cookies } from "next/headers"
import { redirect } from "next/navigation"
import { cache } from "react"
import { createServerApiClient } from "./api/server"
import { LOGIN_ERROR } from "./login-errors"

/** Permission names of the API matrix (Domain/Access/Permission.cs, camelCase). */
export type Permission =
  | "viewDashboard"
  | "viewStudents"
  | "manageStudents"
  | "viewStudentPrivateData"
  | "viewClasses"
  | "manageClasses"
  | "viewSchedule"
  | "takeAttendance"
  | "viewEvaluations"
  | "evaluateStudents"
  | "approveEvaluations"
  | "viewLibrary"
  | "manageLibrary"
  | "viewCertification"
  | "viewFamilyContent"
  | "manageFamilyContent"
  | "viewTeam"
  | "manageTeam"
  | "viewWall"
  | "publishPosts"
  | "manageSchoolSettings"
  | "manageIntegrations"
  | "viewReports"

export type Role =
  | "platformAdmin"
  | "tenantAdmin"
  | "manager"
  | "coordinator"
  | "teacher"
  | "licensee"

export type MySchool = {
  id: string
  name: string
  kind: "standard" | "licensed"
  role: Role
  seesAllClasses: boolean
  permissions: Permission[]
}

export type MySchools = {
  isPlatformAdmin: boolean
  isTenantAdmin: boolean
  schools: MySchool[]
  hasPausedSchools: boolean
  mustChangePassword: boolean
  profileComplete: boolean
}

/** Cookie with the school chosen in the selector. Only a preference: the API checks every request. */
export const ACTIVE_SCHOOL_COOKIE = "active_school"

/** Schools of the signed-in user on this host. No session or no access sends the user to the login page. */
export const getMySchools = cache(async (): Promise<MySchools> => {
  const result = await createServerApiClient().get<MySchools>("/api/me/schools")

  if (result.ok) return result.data
  if (result.error.status === 403)
    redirect(`/login?erro=${LOGIN_ERROR.notTenantMember}`)
  if (result.error.status === 401)
    redirect(`/login?erro=${LOGIN_ERROR.sessionExpired}`)
  throw new Error(`Could not load the schools of the user: ${result.error.code}`)
})

/** The school chosen in the selector, or the first one; null when the user has no active school. */
export const getActiveSchool = cache(async (): Promise<MySchool | null> => {
  const { schools } = await getMySchools()
  const chosen = (await cookies()).get(ACTIVE_SCHOOL_COOKIE)?.value
  return schools.find((s) => s.id === chosen) ?? schools[0] ?? null
})

/** Active school with the permission, or the "no access" page. For pages of a module. */
export async function requireSchool(permission?: Permission): Promise<MySchool> {
  const school = await getActiveSchool()
  if (!school) redirect("/")
  if (permission && !school.permissions.includes(permission))
    redirect("/access-denied")
  return school
}

/** Pages reserved to tenant (or platform) admins. */
export async function requireTenantAdmin(): Promise<MySchools> {
  const mine = await getMySchools()
  if (!mine.isTenantAdmin && !mine.isPlatformAdmin) redirect("/access-denied")
  return mine
}

/** API client of Server Components bound to the active school. */
export async function schoolApi(permission?: Permission) {
  const school = await requireSchool(permission)
  return { school, api: createServerApiClient({ schoolId: school.id }) }
}
