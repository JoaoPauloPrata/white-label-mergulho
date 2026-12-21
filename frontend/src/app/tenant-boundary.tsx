import { headers } from "next/headers"
import { redirect } from "next/navigation"
import { Toaster } from "@/components/ui/sonner"
import { BrandingProvider } from "@/components/branding-provider"
import { themeCss } from "@/lib/branding"
import { REQUEST_PATH_HEADER, safeRequestPath } from "@/lib/request-path"
import { getCurrentTenant, type TenantResolution } from "@/lib/tenant"
import { messages } from "@/messages/pt-BR"

type BlockedStatus = Exclude<TenantResolution["status"], "ok">

/**
 * Renders the app only when the request host belongs to an active tenant, with the tenant theme applied in
 * the same HTML chunk (no flash of the wrong brand) and the branding available to Client Components.
 */
export async function TenantBoundary({
  children,
}: {
  children: React.ReactNode
}) {
  const resolution = await getCurrentTenant()

  if (resolution.status !== "ok")
    return <TenantBlocked status={resolution.status} />

  await redirectToPrimaryHost(resolution.tenant.primaryHost)

  const { branding } = resolution.tenant
  return (
    <>
      {/* Built from a fixed token map with validated hex values only (lib/branding.ts). */}
      <style
        id="tenant-theme"
        dangerouslySetInnerHTML={{ __html: themeCss(branding.theme) }}
      />
      <BrandingProvider branding={branding}>
        {children}
        <Toaster position="top-center" richColors closeButton />
      </BrandingProvider>
    </>
  )
}

/**
 * A client reachable on several hosts (platform subdomain and own domain, task 014) is served on its primary one:
 * the others redirect there, keeping the path. Sessions are per host, so this also keeps a single login.
 */
async function redirectToPrimaryHost(primaryHost: string) {
  const requestHeaders = await headers()
  const host = requestHeaders.get("host")?.split(":")[0]?.toLowerCase()
  if (!host || host === primaryHost) return

  redirect(`https://${primaryHost}${safeRequestPath(requestHeaders.get(REQUEST_PATH_HEADER))}`)
}

function TenantBlocked({ status }: { status: BlockedStatus }) {
  const text = messages.tenant[status]

  return (
    <main className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center gap-3 px-4 py-12">
      <div role="alert" className="flex flex-col gap-2">
        <h1 className="font-heading text-2xl font-semibold tracking-tight text-balance">
          {text.title}
        </h1>
        <p className="text-base text-muted-foreground">{text.description}</p>
      </div>
    </main>
  )
}
