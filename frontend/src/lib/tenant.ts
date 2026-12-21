import "server-only"
import { redirect } from "next/navigation"
import { cache } from "react"
import { createServerApiClient } from "./api/server"
import { PLATFORM_OPERATOR_SLUG, type Branding } from "./branding"
import { renderTerms } from "./vocabulary"

/** `primaryHost`: canonical address of the client (task 014); its other hosts redirect there. */
export type CurrentTenant = { slug: string; name: string; primaryHost: string; branding: Branding }

export type TenantResolution =
  | { status: "ok"; tenant: CurrentTenant }
  | { status: "not-found" | "suspended" | "unavailable" }

/**
 * Tenant of the request host, as resolved by the API (the source of truth; it also caches the
 * host → tenant lookup and the branding). Deduplicated per request, so any Server Component can call it.
 */
export const getCurrentTenant = cache(async (): Promise<TenantResolution> => {
  const result = await createServerApiClient().get<CurrentTenant>("/api/tenant")

  if (result.ok) return { status: "ok", tenant: result.data }
  if (result.error.status === 404) return { status: "not-found" }
  if (result.error.status === 403) return { status: "suspended" }
  return { status: "unavailable" }
})

/** Text renderer with the tenant terms and product name, for Server Components. */
export async function getText(): Promise<(template: string) => string> {
  const resolution = await getCurrentTenant()
  if (resolution.status !== "ok") return (template) => template
  const { branding } = resolution.tenant
  return (template) =>
    renderTerms(template, branding.terms).replaceAll(
      "{productName}",
      branding.productName,
    )
}

/** Whether the request host is the platform operator's tenant, which only has the client console. */
export async function isPlatformOperator(): Promise<boolean> {
  const resolution = await getCurrentTenant()
  return resolution.status === "ok" && resolution.tenant.slug === PLATFORM_OPERATOR_SLUG
}

/** Sends the platform operator's tenant to the client console: it has no schools, levels or brand of its own. */
export async function redirectPlatformOperator(): Promise<void> {
  if (await isPlatformOperator()) redirect("/platform")
}
