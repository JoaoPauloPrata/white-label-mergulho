/** Request header the proxy fills with the path and query of the page request. */
export const REQUEST_PATH_HEADER = "x-request-path"

/**
 * Path to keep when sending the visitor to another host. The header can be forged by the browser, so only a local
 * path is accepted ("/x", not "//other.host"); anything else goes to the home page.
 */
export function safeRequestPath(value: string | null): string {
  return value && value.startsWith("/") && !value.startsWith("//") && !value.startsWith("/\\") ? value : "/"
}
