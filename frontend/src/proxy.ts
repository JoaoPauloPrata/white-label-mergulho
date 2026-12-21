import type { NextRequest } from "next/server"
import { REQUEST_PATH_HEADER } from "@/lib/request-path"
import { updateSession } from "@/lib/supabase/proxy"

export async function proxy(request: NextRequest) {
  // Server Components do not see the URL; the redirect to the primary host (task 014) needs it.
  request.headers.set(REQUEST_PATH_HEADER, request.nextUrl.pathname + request.nextUrl.search)
  return await updateSession(request)
}

export const config = {
  matcher: [
    // Pages only: not /api (rewritten to the .NET API, which checks the token itself), Next.js internals, static
    // files or the installed-app files (manifest, icons, service worker), which the browser fetches without a session.
    "/((?!api/|_next/static|_next/image|favicon.ico|manifest.webmanifest|sw.js|pwa-icon/|.*\\.(?:svg|png|jpg|jpeg|gif|webp|ico)$).*)",
  ],
}
