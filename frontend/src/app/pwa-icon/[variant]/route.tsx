import { headers } from "next/headers"
import { ImageResponse } from "next/og"
import { apiBaseUrl } from "@/lib/api/config"
import { getCurrentTenant } from "@/lib/tenant"
import { messages } from "@/messages/pt-BR"

/** any: the logo almost edge to edge; maskable: inside the 80% safe zone the launchers crop to a circle or squircle. */
const VARIANTS: Record<string, { size: number; inset: number }> = {
  "192": { size: 192, inset: 0.1 },
  "512": { size: 512, inset: 0.1 },
  maskable: { size: 512, inset: 0.22 },
  apple: { size: 180, inset: 0.12 },
}

// Neutral defaults while the product identity is not defined: the default theme's surface and primary.
const SURFACE = "#ffffff"
const NEUTRAL = "#171717"

/**
 * App icons of the tenant of the request host (task 015), generated from its logo. Only PNG and JPEG logos are drawn
 * (the renderer does not take WebP); otherwise, and without a logo, the first letter of the product name on the
 * tenant's primary color.
 */
export async function GET(_request: Request, { params }: { params: Promise<{ variant: string }> }) {
  const variant = VARIANTS[(await params).variant]
  if (!variant) return new Response(null, { status: 404 })

  const resolution = await getCurrentTenant()
  const branding = resolution.status === "ok" ? resolution.tenant.branding : null
  const logo = branding?.assets.logo ? await loadImage(branding.assets.logo) : null
  const name = branding?.productName ?? messages.product.defaultName
  const background = logo ? SURFACE : branding?.theme.primary ?? NEUTRAL
  const foreground = branding?.theme.primaryForeground ?? SURFACE
  const { size, inset } = variant
  const inner = Math.round(size * (1 - inset * 2))

  return new ImageResponse(
    (
      <div style={{ width: "100%", height: "100%", display: "flex", alignItems: "center", justifyContent: "center", background }}>
        {logo ? (
          // eslint-disable-next-line @next/next/no-img-element -- ImageResponse draws plain <img> only
          <img src={logo} width={inner} height={inner} style={{ objectFit: "contain" }} alt="" />
        ) : (
          <span style={{ color: foreground, fontSize: Math.round(size * 0.5), fontWeight: 700, lineHeight: 1 }}>
            {(name.trim()[0] ?? "?").toUpperCase()}
          </span>
        )}
      </div>
    ),
    {
      width: size,
      height: size,
      // Per host (the CDN key includes it); the brand version in the URL renews it when the logo changes.
      headers: { "Cache-Control": "public, max-age=86400" },
    },
  )
}

/** The logo as a data URL when it is PNG or JPEG, read through the API on the client's own host. */
async function loadImage(path: string): Promise<string | null> {
  const host = (await headers()).get("host")
  const response = await fetch(`${apiBaseUrl()}${path}`, { headers: host ? { "X-Forwarded-Host": host } : {} }).catch(() => null)
  if (!response?.ok) return null
  const bytes = new Uint8Array(await response.arrayBuffer())
  const type = bytes[0] === 0x89 && bytes[1] === 0x50 ? "image/png" : bytes[0] === 0xff && bytes[1] === 0xd8 ? "image/jpeg" : null
  return type ? `data:${type};base64,${Buffer.from(bytes).toString("base64")}` : null
}
