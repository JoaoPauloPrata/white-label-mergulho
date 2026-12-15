"use client"

import { createContext, useContext, useMemo } from "react"
import { createBrowserApiClient } from "@/lib/api/browser"
import type { MySchool, Permission } from "@/lib/access"

const SchoolContext = createContext<MySchool | null>(null)

export function SchoolProvider({
  school,
  children,
}: {
  school: MySchool | null
  children: React.ReactNode
}) {
  return <SchoolContext value={school}>{children}</SchoolContext>
}

/** Active school of the shell (null for an admin without schools). */
export function useActiveSchool(): MySchool | null {
  return useContext(SchoolContext)
}

/** Whether the active role has the permission. Only to hide UI: the API decides. */
export function useCan(): (permission: Permission) => boolean {
  const school = useActiveSchool()
  return (permission) => !!school?.permissions.includes(permission)
}

/** Browser API client bound to the active school. */
export function useSchoolApi() {
  const school = useActiveSchool()
  return useMemo(() => createBrowserApiClient({ schoolId: school?.id }), [school?.id])
}
