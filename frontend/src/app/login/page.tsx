import { Suspense } from "react"
import { messages } from "@/messages/pt-BR"
import { LoginForm } from "./login-form"

export default function LoginPage() {
  return (
    <main className="mx-auto flex w-full max-w-sm flex-1 flex-col justify-center gap-6 px-4 py-12">
      <header className="flex flex-col gap-2">
        <h1 className="font-heading text-2xl font-semibold tracking-tight">
          {messages.login.title}
        </h1>
        <p className="text-base text-muted-foreground">
          {messages.login.description}
        </p>
      </header>

      {/* Reads ?erro= from the URL, so it renders at request time. */}
      <Suspense>
        <LoginForm />
      </Suspense>

      <p className="text-sm text-muted-foreground">
        {messages.login.noSelfSignup}
      </p>
    </main>
  )
}
