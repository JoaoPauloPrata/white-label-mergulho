import { redirect } from "next/navigation"
import { Suspense } from "react"
import { AppShell } from "@/components/shell/app-shell"
import { BlockedScreen } from "@/components/shell/blocked-screen"
import { getActiveSchool, getMySchools } from "@/lib/access"
import { isPlatformOperator as isOperatorTenant } from "@/lib/tenant"
import { requireCurrentUser } from "@/lib/user"
import { LoadingState } from "@/components/ui/spinner"

/** Frame of every signed-in page (task 026), with the access gates of task 025. */
export default function AppLayout({ children }: LayoutProps<"/">) {
  return (
    <Suspense fallback={<LoadingState className="min-h-svh" />}>
      <Gate>{children}</Gate>
    </Suspense>
  )
}

async function Gate({ children }: { children: React.ReactNode }) {
  const [user, mine, active, isPlatformOperator] = await Promise.all([
    requireCurrentUser(),
    getMySchools(),
    getActiveSchool(),
    isOperatorTenant(),
  ])
  const isAdmin = mine.isTenantAdmin || mine.isPlatformAdmin

  // Forced steps (tasks 023, 024): the API refuses the rest while the password change is pending.
  if (mine.mustChangePassword || !mine.profileComplete) redirect("/account")

  // Admins keep the frame even without schools (a new client starts by creating them).
  if (!active && !isAdmin)
    return <BlockedScreen kind={mine.hasPausedSchools ? "paused" : "noAccess"} />

  return (
    <AppShell user={user} mine={mine} activeSchool={active} isPlatformOperator={isPlatformOperator}>
      {children}
    </AppShell>
  )
}
