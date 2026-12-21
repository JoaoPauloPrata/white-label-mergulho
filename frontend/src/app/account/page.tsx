import { ArrowLeft } from "lucide-react"
import { headers } from "next/headers"
import Link from "next/link"
import { Suspense } from "react"
import { Button } from "@/components/ui/button"
import { createServerApiClient } from "@/lib/api/server"
import { getMySchools } from "@/lib/access"
import { requireCurrentUser } from "@/lib/user"
import { accessMessages } from "@/messages/access.pt-BR"
import { AccountForms, type MyProfile } from "./account-forms"
import { McpTokens, type AccessToken } from "./mcp-tokens"
import { LoadingState } from "@/components/ui/spinner"

export const metadata = { title: accessMessages.account.title }

/**
 * Own account: personal data and password (tasks 023, 024). Outside the app frame so the forced steps
 * (password change, incomplete profile) never loop back to it.
 */
export default function AccountPage() {
  return (
    <main className="mx-auto flex w-full max-w-xl flex-1 flex-col gap-6 px-4 py-10">
      <Suspense fallback={<LoadingState className="min-h-40" />}>
        <Account />
      </Suspense>
    </main>
  )
}

async function Account() {
  await requireCurrentUser()
  const api = createServerApiClient()
  const [mine, profile, tokens, host] = await Promise.all([
    getMySchools(),
    api.get<MyProfile>("/api/me/profile"),
    api.get<AccessToken[]>("/api/me/tokens"),
    headers().then((h) => h.get("host") ?? ""),
  ])
  if (!profile.ok) throw new Error(`Could not load the profile: ${profile.error.code}`)

  // The MCP server lives on this client's own host (task 151); local hosts are plain http.
  const local = host.startsWith("localhost") || host.includes(".localhost")
  const serverUrl = `${local ? "http" : "https"}://${host}/api/mcp`
  const serverName = host.split(".")[0].replace(/[^a-z0-9-]/gi, "") || "plataforma"

  const forced = mine.mustChangePassword ? "password" : !mine.profileComplete ? "profile" : null
  const text = accessMessages.account

  return (
    <>
      <header className="flex flex-col gap-2">
        <div className="flex items-center gap-3">
          {/* Hidden during the forced steps: the user has to finish them before going back. */}
          {!forced && (
            <Button
              variant="outline"
              size="icon"
              className="size-11 shrink-0 rounded-full"
              aria-label={text.backToApp}
              render={<Link href="/" />}
            >
              <ArrowLeft aria-hidden className="size-5" />
            </Button>
          )}
          <h1 className="font-heading text-2xl font-semibold tracking-tight">
            {forced === "profile" ? text.completeTitle : text.title}
          </h1>
        </div>
        {forced === "profile" && <p className="text-base text-muted-foreground">{text.completeDescription}</p>}
        {forced === "password" && <p role="alert" className="text-base">{text.forcedPassword}</p>}
      </header>
      <AccountForms profile={profile.data} forced={forced} />
      {!forced && tokens.ok && <McpTokens tokens={tokens.data} serverUrl={serverUrl} serverName={serverName} />}
      {!forced && (
        <Link href="/" className="inline-flex min-h-11 items-center text-sm underline underline-offset-4">
          {text.backToApp}
        </Link>
      )}
    </>
  )
}
