import "server-only"
import { headers } from "next/headers"
import { createApiClient } from "./client"

/**
 * API client for Server Components. Forwards the host of the incoming request in X-Forwarded-Host,
 * the same header the /api rewrite sends from the browser, so the API resolves the same tenant.
 */
export function createServerApiClient() {
  return createApiClient({
    getDefaultHeaders: async (): Promise<HeadersInit> => {
      const host = (await headers()).get("host")
      return host ? { "X-Forwarded-Host": host } : {}
    },
  })
}
