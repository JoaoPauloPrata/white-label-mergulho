/**
 * Base URL of the .NET API.
 * - Server (Server Components, Route Handlers): API_BASE_URL, the API's internal address.
 * - Browser: same origin. `/api/*` is rewritten by Next.js to the API on the client's own host
 *   (next.config.ts), so the API sees that host and resolves the tenant from it.
 */
export function apiBaseUrl(): string {
  if (typeof window !== "undefined") return ""

  const url = process.env.API_BASE_URL
  if (!url) {
    throw new Error("API base URL is not configured (API_BASE_URL).")
  }

  return url.replace(/\/+$/, "")
}
