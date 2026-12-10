import { createSupabaseBrowserClient } from "@/lib/supabase/client"
import { createApiClient } from "./client"

/** API client for Client Components: same origin (/api rewrite) with the session's access token. */
export function createBrowserApiClient() {
  const supabase = createSupabaseBrowserClient()

  return createApiClient({
    getAccessToken: async () =>
      (await supabase.auth.getSession()).data.session?.access_token ?? null,
  })
}
