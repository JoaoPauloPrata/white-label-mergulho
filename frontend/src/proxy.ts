import type { NextRequest } from "next/server"
import { updateSession } from "@/lib/supabase/proxy"

export async function proxy(request: NextRequest) {
  return await updateSession(request)
}

export const config = {
  matcher: [
    // Pages only: not /api (rewritten to the .NET API, which checks the token itself), Next.js internals, static
    // files or the installed-app files (manifest, icons, service worker), which the browser fetches without a session.
    "/((?!api/|_next/static|_next/image|favicon.ico|manifest.webmanifest|sw.js|pwa-icon/|.*\\.(?:svg|png|jpg|jpeg|gif|webp|ico)$).*)",
  ],
}
