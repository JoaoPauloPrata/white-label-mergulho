/**
 * Base URL of the .NET API. The Next.js server may reach the API through a different address
 * than the browser (internal network), so each side has its own variable.
 */
export function apiBaseUrl(): string {
  const url =
    typeof window === "undefined"
      ? (process.env.API_BASE_URL ?? process.env.NEXT_PUBLIC_API_BASE_URL)
      : process.env.NEXT_PUBLIC_API_BASE_URL

  if (!url) {
    throw new Error(
      "API base URL is not configured (API_BASE_URL / NEXT_PUBLIC_API_BASE_URL).",
    )
  }

  return url.replace(/\/+$/, "")
}
