import { getCurrentTenant, type TenantResolution } from "@/lib/tenant"
import { messages } from "@/messages/pt-BR"

type BlockedStatus = Exclude<TenantResolution["status"], "ok">

/** Renders the app only when the request host belongs to an active tenant. */
export async function TenantBoundary({
  children,
}: {
  children: React.ReactNode
}) {
  const resolution = await getCurrentTenant()

  if (resolution.status !== "ok")
    return <TenantBlocked status={resolution.status} />

  return children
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
