import "server-only"
import { headers } from "next/headers"
import { createSupabaseServerClient } from "@/lib/supabase/server"
import { createApiClient } from "./client"

/**
 * API client for Server Components. Forwards the host of the incoming request in X-Forwarded-Host,
 * the same header the /api rewrite sends from the browser, so the API resolves the same tenant, and
 * the session's access token (the API validates it; reading it from the cookie here is enough).
 */
export function createServerApiClient() {
  return createApiClient({
    getDefaultHeaders: async (): Promise<HeadersInit> => {
      const host = (await headers()).get("host")
      return host ? { "X-Forwarded-Host": host } : {}
    },
    getAccessToken: async () => {
      const supabase = await createSupabaseServerClient()
      return (
        (await supabase.auth.getSession()).data.session?.access_token ?? null
      )
    },
  })
}
