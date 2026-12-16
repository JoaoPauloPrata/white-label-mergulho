import "server-only"
import { createServerClient } from "@supabase/ssr"
import { cookies } from "next/headers"

/** Supabase client for Server Components. The proxy refreshes the session; here it is only read. */
export async function createSupabaseServerClient() {
  const cookieStore = await cookies()

  return createServerClient(
    process.env.NEXT_PUBLIC_SUPABASE_URL!,
    process.env.NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY!,
    {
      cookies: {
        getAll() {
          return cookieStore.getAll()
        },
        setAll(cookiesToSet) {
          try {
            cookiesToSet.forEach(({ name, value, options }) =>
              cookieStore.set(name, value, options),
            )
          } catch {
            // Called from a Server Component, which cannot write cookies: the proxy does it.
          }
        },
      },
    },
  )
}
