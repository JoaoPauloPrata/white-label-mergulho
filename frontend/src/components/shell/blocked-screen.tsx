import Link from "next/link"
import { Button } from "@/components/ui/button"
import { SignOutButton } from "@/components/sign-out-button"
import { getText } from "@/lib/tenant"
import { messages } from "@/messages/pt-BR"

type Kind = "noAccess" | "paused" | "denied"

/** Explains why the user cannot go on (task 025). The API refuses the same requests. */
export async function BlockedScreen({ kind }: { kind: Kind }) {
  const t = await getText()
  const text = messages.blocked[kind]

  return (
    <main className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center gap-6 px-4 py-12">
      <div role="alert" className="flex flex-col gap-2">
        <h1 className="font-heading text-2xl font-semibold tracking-tight text-balance">
          {t(text.title)}
        </h1>
        <p className="text-base text-muted-foreground">{t(text.description)}</p>
      </div>
      <div className="flex flex-wrap gap-3">
        {kind === "denied" && (
          <Button render={<Link href="/" />} className="h-11 px-4">
            {messages.blocked.denied.back}
          </Button>
        )}
        <SignOutButton />
      </div>
    </main>
  )
}
