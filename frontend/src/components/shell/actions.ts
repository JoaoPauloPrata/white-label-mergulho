"use server"

import { cookies } from "next/headers"
import { ACTIVE_SCHOOL_COOKIE, getMySchools } from "@/lib/access"

/** Remembers the school chosen in the selector. Only ids the user can reach are stored. */
export async function selectSchool(schoolId: string): Promise<boolean> {
  const { schools } = await getMySchools()
  if (!schools.some((s) => s.id === schoolId)) return false

  ;(await cookies()).set(ACTIVE_SCHOOL_COOKIE, schoolId, {
    path: "/",
    sameSite: "lax",
    secure: process.env.NODE_ENV === "production",
    maxAge: 60 * 60 * 24 * 365,
  })
  return true
}
