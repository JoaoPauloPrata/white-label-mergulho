import Link from "next/link"
import { Suspense } from "react"
import { createServerApiClient } from "@/lib/api/server"
import { getMySchools } from "@/lib/access"
import { requireCurrentUser } from "@/lib/user"
import { accessMessages } from "@/messages/access.pt-BR"
import { AccountForms, type MyProfile } from "./account-forms"

export const metadata = { title: accessMessages.account.title }

/**
 * Own account: personal data and password (tasks 023, 024). Outside the app frame so the forced steps
 * (password change, incomplete profile) never loop back to it.
 */
export default function AccountPage() {
  return (
    <main className="mx-auto flex w-full max-w-xl flex-1 flex-col gap-6 px-4 py-10">
      <Suspense fallback={<div className="h-40" aria-busy="true" />}>
        <Account />
      </Suspense>
    </main>
  )
}

async function Account() {
  await requireCurrentUser()
  const [mine, profile] = await Promise.all([
    getMySchools(),
    createServerApiClient().get<MyProfile>("/api/me/profile"),
  ])
  if (!profile.ok) throw new Error(`Could not load the profile: ${profile.error.code}`)

  const forced = mine.mustChangePassword ? "password" : !mine.profileComplete ? "profile" : null
  const text = accessMessages.account

  return (
    <>
      <header className="flex flex-col gap-2">
        <h1 className="font-heading text-2xl font-semibold tracking-tight">
          {forced === "profile" ? text.completeTitle : text.title}
        </h1>
        {forced === "profile" && <p className="text-base text-muted-foreground">{text.completeDescription}</p>}
        {forced === "password" && <p role="alert" className="text-base">{text.forcedPassword}</p>}
      </header>
      <AccountForms profile={profile.data} forced={forced} />
      {!forced && (
        <Link href="/" className="inline-flex min-h-11 items-center text-sm underline underline-offset-4">
          {text.backToApp}
        </Link>
      )}
    </>
  )
}
