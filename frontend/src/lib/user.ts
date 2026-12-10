import "server-only"
import { redirect } from "next/navigation"
import { cache } from "react"
import { LOGIN_ERROR } from "./login-errors"
import { createServerApiClient } from "./api/server"

export type CurrentUser = { id: string; email: string | null }

/**
 * The signed-in user as accepted by the API (valid token and member of this host's tenant).
 * Anything else sends the user back to the login page with the reason.
 */
export const requireCurrentUser = cache(async (): Promise<CurrentUser> => {
  const result = await createServerApiClient().get<CurrentUser>("/api/me")

  if (result.ok) return result.data
  if (result.error.status === 403)
    redirect(`/login?erro=${LOGIN_ERROR.notTenantMember}`)
  if (result.error.status === 401)
    redirect(`/login?erro=${LOGIN_ERROR.sessionExpired}`)
  throw new Error(`Could not load the current user: ${result.error.code}`)
})
