import "server-only"
import { cache } from "react"
import { createServerApiClient } from "./api/server"

export type CurrentTenant = { slug: string; name: string }

export type TenantResolution =
  | { status: "ok"; tenant: CurrentTenant }
  | { status: "not-found" | "suspended" | "unavailable" }

/**
 * Tenant of the request host, as resolved by the API (the source of truth; it also caches the
 * host → tenant lookup). Deduplicated per request, so any Server Component can call it.
 */
export const getCurrentTenant = cache(async (): Promise<TenantResolution> => {
  const result = await createServerApiClient().get<CurrentTenant>("/api/tenant")

  if (result.ok) return { status: "ok", tenant: result.data }
  if (result.error.status === 404) return { status: "not-found" }
  if (result.error.status === 403) return { status: "suspended" }
  return { status: "unavailable" }
})
