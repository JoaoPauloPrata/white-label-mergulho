"use client"

import { Eye, EyeOff } from "lucide-react"
import { useRouter, useSearchParams } from "next/navigation"
import { useEffect, useState, type FormEvent } from "react"
import type { AuthError } from "@supabase/supabase-js"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { createBrowserApiClient } from "@/lib/api/browser"
import { LOGIN_ERROR } from "@/lib/login-errors"
import { createSupabaseBrowserClient } from "@/lib/supabase/client"
import { messages } from "@/messages/pt-BR"

const errorFromParam: Record<string, string> = {
  [LOGIN_ERROR.notTenantMember]: messages.login.notTenantMember,
  [LOGIN_ERROR.sessionExpired]: messages.login.sessionExpired,
}

export function LoginForm() {
  const router = useRouter()
  const searchParams = useSearchParams()
  const reason = searchParams.get("erro")

  const [error, setError] = useState<string | null>(
    reason ? (errorFromParam[reason] ?? null) : null,
  )
  const [submitting, setSubmitting] = useState(false)
  const [showPassword, setShowPassword] = useState(false)

  // Sent back because the session is not usable on this host: drop it so the user can sign in again.
  useEffect(() => {
    if (reason) void createSupabaseBrowserClient().auth.signOut()
  }, [reason])

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    setSubmitting(true)
    setError(null)

    const supabase = createSupabaseBrowserClient()
    const { error: signInError } = await supabase.auth.signInWithPassword({
      email: String(form.get("email") ?? ""),
      password: String(form.get("password") ?? ""),
    })

    if (signInError) {
      setError(signInErrorMessage(signInError))
      setSubmitting(false)
      return
    }

    // The account is valid in Supabase Auth, but it only gets in if it belongs to this host's client.
    const me = await createBrowserApiClient().get("/api/me")
    if (!me.ok) {
      await supabase.auth.signOut()
      setError(
        me.error.status === 403
          ? messages.login.notTenantMember
          : me.error.title,
      )
      setSubmitting(false)
      return
    }

    router.replace("/")
    router.refresh()
  }

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-4" noValidate>
      <div className="flex flex-col gap-2">
        <Label htmlFor="email">{messages.login.email}</Label>
        <Input
          id="email"
          name="email"
          type="email"
          autoComplete="email"
          inputMode="email"
          required
          className="h-11"
          aria-describedby={error ? "login-error" : undefined}
        />
      </div>

      <div className="flex flex-col gap-2">
        <Label htmlFor="password">{messages.login.password}</Label>
        <div className="relative">
          <Input
            id="password"
            name="password"
            type={showPassword ? "text" : "password"}
            autoComplete="current-password"
            required
            className="h-11 pr-12"
            aria-describedby={error ? "login-error" : undefined}
          />
          <Button
            type="button"
            variant="ghost"
            size="icon"
            className="absolute top-0 right-0 size-11"
            onClick={() => setShowPassword((value) => !value)}
            aria-label={
              showPassword
                ? messages.login.hidePassword
                : messages.login.showPassword
            }
            aria-pressed={showPassword}
          >
            {showPassword ? <EyeOff aria-hidden /> : <Eye aria-hidden />}
          </Button>
        </div>
      </div>

      {error && (
        <p id="login-error" role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}

      <Button
        type="submit"
        className="h-11 w-full text-base"
        disabled={submitting}
      >
        {submitting ? messages.login.submitting : messages.login.submit}
      </Button>
    </form>
  )
}

function signInErrorMessage(error: AuthError): string {
  if (error.status === 429 || error.code === "over_request_rate_limit") {
    return messages.login.tooManyAttempts
  }
  if (error.code === "email_not_confirmed")
    return messages.login.emailNotConfirmed
  if (error.code === "invalid_credentials")
    return messages.login.invalidCredentials
  return messages.errors.unexpected
}
