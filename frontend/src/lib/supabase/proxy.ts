import { createServerClient } from "@supabase/ssr"
import { NextResponse, type NextRequest } from "next/server"

export const LOGIN_PATH = "/login"

/** Pages open without a session: login, signup by invitation and password reset with a code. */
const PUBLIC_PATHS = [LOGIN_PATH, "/signup", "/reset-password"]

/**
 * Refreshes the Supabase session cookies on every page request and sends visitors without a valid
 * session to the login page. `getClaims()` verifies the JWT signature with the project's public keys,
 * so a forged cookie does not pass. This is only the optimistic gate: the API validates the token and
 * the tenant membership again on every call.
 */
export async function updateSession(request: NextRequest) {
  let response = NextResponse.next({ request })

  const supabase = createServerClient(
    process.env.NEXT_PUBLIC_SUPABASE_URL!,
    process.env.NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY!,
    {
      cookies: {
        getAll() {
          return request.cookies.getAll()
        },
        setAll(cookiesToSet, headers) {
          cookiesToSet.forEach(({ name, value }) =>
            request.cookies.set(name, value),
          )
          response = NextResponse.next({ request })
          cookiesToSet.forEach(({ name, value, options }) =>
            response.cookies.set(name, value, options),
          )
          // Cache headers that keep CDNs from serving one user's session to another.
          Object.entries(headers).forEach(([key, value]) =>
            response.headers.set(key, value),
          )
        },
      },
    },
  )

  // Nothing may run between createServerClient and getClaims (session refresh depends on it).
  const { data } = await supabase.auth.getClaims()

  const isPublic = PUBLIC_PATHS.some((path) => request.nextUrl.pathname.startsWith(path))
  if (!data?.claims && !isPublic) {
    const url = request.nextUrl.clone()
    url.pathname = LOGIN_PATH
    url.search = ""
    return NextResponse.redirect(url)
  }

  return response
}
