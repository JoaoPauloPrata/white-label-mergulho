import type { Metadata, Viewport } from "next"
import { Suspense } from "react"
import { ServiceWorker } from "@/components/service-worker"
import { getCurrentTenant } from "@/lib/tenant"
import { messages } from "@/messages/pt-BR"
import { TenantBoundary } from "./tenant-boundary"
import "./globals.css"

/** Title and favicon of the tenant of the request host (task 012). */
export async function generateMetadata(): Promise<Metadata> {
  const resolution = await getCurrentTenant()
  if (resolution.status !== "ok")
    return { title: messages.product.defaultName }

  const { branding } = resolution.tenant
  return {
    title: { default: branding.productName, template: `%s · ${branding.productName}` },
    applicationName: branding.productName,
    icons: {
      ...(branding.assets.favicon ? { icon: branding.assets.favicon } : {}),
      apple: `/pwa-icon/apple?v=${branding.version}`,
    },
    // Installed app (task 015): iOS reads these instead of the manifest.
    appleWebApp: { capable: true, title: branding.productName, statusBarStyle: "default" },
  }
}

export const viewport: Viewport = {
  width: "device-width",
  initialScale: 1,
}

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html lang="pt-BR" className="h-full antialiased">
      <body className="flex min-h-full flex-col">
        {/* The tenant depends on the request host, so it streams after the static shell, together with
            the theme <style>: nothing of the app is painted before the tenant colors arrive. */}
        <Suspense>
          <TenantBoundary>{children}</TenantBoundary>
        </Suspense>
        <ServiceWorker />
      </body>
    </html>
  )
}
