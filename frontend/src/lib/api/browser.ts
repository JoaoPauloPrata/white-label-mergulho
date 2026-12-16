import { createSupabaseBrowserClient } from "@/lib/supabase/client"
import { createApiClient } from "./client"

/**
 * API client for Client Components: same origin (/api rewrite) with the session's access token and, for
 * school endpoints, the active school (X-School-Id).
 */
export function createBrowserApiClient({ schoolId }: { schoolId?: string } = {}) {
  const supabase = createSupabaseBrowserClient()

  return createApiClient({
    getDefaultHeaders: (): HeadersInit => (schoolId ? { "X-School-Id": schoolId } : {}),
    getAccessToken: async () =>
      (await supabase.auth.getSession()).data.session?.access_token ?? null,
  })
}
