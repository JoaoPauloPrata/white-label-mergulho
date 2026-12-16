import { createBrowserClient } from "@supabase/ssr"

/**
 * Supabase client for Client Components (singleton inside @supabase/ssr). Only Auth is used:
 * all data goes through the .NET API. The session lives in cookies scoped to the current host,
 * so each client (tenant) host has its own session.
 */
export function createSupabaseBrowserClient() {
  return createBrowserClient(
    process.env.NEXT_PUBLIC_SUPABASE_URL!,
    process.env.NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY!,
  )
}
