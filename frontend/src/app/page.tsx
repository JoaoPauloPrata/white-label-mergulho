import { Suspense } from "react"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { getCurrentTenant } from "@/lib/tenant"
import { requireCurrentUser } from "@/lib/user"
import { format, messages } from "@/messages/pt-BR"
import { ApiStatus, ApiStatusFallback } from "./api-status"
import { SignOutButton } from "./sign-out-button"

export default function Home() {
  return (
    <main className="mx-auto flex w-full max-w-3xl flex-1 flex-col gap-8 px-4 py-12 sm:px-6 sm:py-16">
      <header className="flex min-w-0 flex-col gap-2">
        <h1 className="font-heading text-3xl font-semibold tracking-tight text-balance">
          {/* Non-breaking space keeps the line height while the name streams in. */}
          <Suspense fallback={" "}>
            <TenantName />
          </Suspense>
        </h1>
        <p className="text-base text-muted-foreground">
          {messages.home.description}
        </p>
      </header>

      <Suspense fallback={<div className="h-11" />}>
        <SessionBar />
      </Suspense>

      <Card className="w-full max-w-md">
        <CardHeader>
          <CardTitle>
            <h2>{messages.apiStatus.title}</h2>
          </CardTitle>
        </CardHeader>
        <CardContent aria-live="polite">
          <Suspense fallback={<ApiStatusFallback />}>
            <ApiStatus />
          </Suspense>
        </CardContent>
      </Card>
    </main>
  )
}

async function TenantName() {
  const resolution = await getCurrentTenant()
  // Rendered inside TenantBoundary, so the tenant is always resolved here.
  return resolution.status === "ok" ? resolution.tenant.name : null
}

async function SessionBar() {
  const user = await requireCurrentUser()

  return (
    <div className="flex min-w-0 flex-wrap items-center justify-between gap-3">
      <p className="min-w-0 truncate text-sm text-muted-foreground">
        {format(messages.session.signedInAs, { email: user.email ?? "" })}
      </p>
      <SignOutButton />
    </div>
  )
}
