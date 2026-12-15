import { getCurrentTenant } from "@/lib/tenant"

/** Centered frame of the pages open without a session (signup, password reset), with the tenant logo. */
export async function PublicPage({
  title,
  children,
}: {
  title: string
  children: React.ReactNode
}) {
  const resolution = await getCurrentTenant()
  const branding = resolution.status === "ok" ? resolution.tenant.branding : null

  return (
    <main className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center gap-6 px-4 py-12">
      <header className="flex flex-col gap-4">
        {branding?.assets.logo ? (
          // eslint-disable-next-line @next/next/no-img-element
          <img src={branding.assets.logo} alt={branding.productName} className="h-12 w-auto max-w-full self-start object-contain" />
        ) : (
          branding && <p className="font-heading text-lg font-semibold">{branding.productName}</p>
        )}
        <h1 className="font-heading text-2xl font-semibold tracking-tight text-balance">{title}</h1>
      </header>
      {children}
    </main>
  )
}
