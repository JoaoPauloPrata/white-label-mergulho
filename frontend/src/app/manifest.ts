import type { MetadataRoute } from "next"
import { getCurrentTenant } from "@/lib/tenant"
import { messages } from "@/messages/pt-BR"

// Neutral defaults (the product identity is not defined yet): white surface, like the default theme.
const SURFACE = "#ffffff"

/**
 * Web app manifest of the tenant of the request host (task 015): the installed app carries the client's name, colors
 * and icons. Request-time (reads the host), so every client gets its own.
 */
export default async function manifest(): Promise<MetadataRoute.Manifest> {
  const resolution = await getCurrentTenant()
  const branding = resolution.status === "ok" ? resolution.tenant.branding : null
  const name = branding?.productName ?? messages.product.defaultName
  // A new brand version changes the icon URLs, so installed apps pick the new icons up.
  const v = `?v=${branding?.version ?? 0}`

  return {
    id: "/",
    name,
    short_name: name.length > 12 ? name.slice(0, 12).trimEnd() : name,
    start_url: "/",
    scope: "/",
    display: "standalone",
    lang: "pt-BR",
    background_color: SURFACE,
    theme_color: branding?.theme.primary ?? SURFACE,
    icons: [
      { src: `/pwa-icon/192${v}`, sizes: "192x192", type: "image/png", purpose: "any" },
      { src: `/pwa-icon/512${v}`, sizes: "512x512", type: "image/png", purpose: "any" },
      { src: `/pwa-icon/maskable${v}`, sizes: "512x512", type: "image/png", purpose: "maskable" },
    ],
  }
}
