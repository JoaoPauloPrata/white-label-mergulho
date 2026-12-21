"use client"

import Link from "next/link"
import { useState, type FormEvent } from "react"
import { useText } from "@/components/branding-provider"
import { FormField, fieldErrors } from "@/components/form-field"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { createApiClient } from "@/lib/api/client"
import { accessMessages } from "@/messages/access.pt-BR"
import { messages } from "@/messages/pt-BR"

const text = accessMessages
const api = createApiClient()

type Preview = { fullName: string; role: keyof typeof messages.shell.roles; schools: string[]; hasAccount: boolean }

export function SignupForm() {
  const t = useText()
  const [step, setStep] = useState<"code" | "data" | "done">("code")
  const [email, setEmail] = useState("")
  const [code, setCode] = useState("")
  const [preview, setPreview] = useState<Preview | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [fields, setFields] = useState<Record<string, string>>({})
  const [busy, setBusy] = useState(false)

  async function check(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    const result = await api.post<Preview>("/api/signup/preview", { email, code })
    setBusy(false)
    if (!result.ok) return setError(result.error.title)
    setPreview(result.data)
    setStep("data")
  }

  async function complete(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const password = String(form.get("password") ?? "")
    if (!preview?.hasAccount && password !== form.get("confirm")) {
      setFields({ confirm: text.common.passwordsDiffer })
      return
    }

    setBusy(true)
    setError(null)
    setFields({})
    const result = await api.post("/api/signup/complete", {
      email,
      code,
      fullName: form.get("fullName"),
      cpf: form.get("cpf"),
      phone: form.get("phone") || null,
      birthDate: form.get("birthDate"),
      password,
    })
    setBusy(false)
    if (!result.ok) {
      setFields(fieldErrors(result.error.fieldErrors))
      return setError(result.error.title)
    }
    setStep("done")
  }

  if (step === "done")
    return (
      <div className="flex flex-col gap-4">
        <p role="status" className="text-base">{text.signup.done}</p>
        <Button render={<Link href="/login" />} className="h-11">{text.common.goToLogin}</Button>
      </div>
    )

  if (step === "code" || !preview)
    return (
      <form onSubmit={check} className="flex flex-col gap-4" noValidate>
        <p className="text-base text-muted-foreground">{text.signup.stepCode}</p>
        <FormField id="email" label={text.common.email}>
          {(props) => (
            <Input {...props} type="email" autoComplete="email" inputMode="email" required value={email}
              onChange={(e) => setEmail(e.target.value)} className="h-11 text-base" />
          )}
        </FormField>
        <FormField id="code" label={text.common.code} help={text.common.codeHelp}>
          {(props) => (
            <Input {...props} required autoComplete="one-time-code" autoCapitalize="characters" spellCheck={false}
              value={code} onChange={(e) => setCode(e.target.value)} className="h-11 font-mono text-base uppercase" />
          )}
        </FormField>
        {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
        <Button type="submit" className="h-11 text-base" loading={busy} disabled={!email || !code}>
          {busy ? text.common.sending : text.common.continue}
        </Button>
        <Link href="/login" className="text-sm underline underline-offset-4">{text.common.back}</Link>
      </form>
    )

  return (
    <form onSubmit={complete} className="flex flex-col gap-4" noValidate>
      <p className="text-base text-muted-foreground">{text.signup.stepData}</p>
      <p className="rounded-md bg-muted p-3 text-sm">
        {t(text.signup.invitedAs, { role: t(messages.shell.roles[preview.role]), schools: preview.schools.join(", ") })}
      </p>
      <FormField id="fullName" label={text.common.fullName} error={fields.fullName}>
        {(props) => <Input {...props} name="fullName" required autoComplete="name" defaultValue={preview.fullName} className="h-11 text-base" />}
      </FormField>
      <FormField id="cpf" label={text.common.cpf} error={fields.cpf}>
        {(props) => <Input {...props} name="cpf" required inputMode="numeric" autoComplete="off" placeholder="000.000.000-00" className="h-11 text-base" />}
      </FormField>
      <FormField id="phone" label={text.common.phone} error={fields.phone}>
        {(props) => <Input {...props} name="phone" type="tel" inputMode="tel" autoComplete="tel" placeholder="(00) 00000-0000" className="h-11 text-base" />}
      </FormField>
      <FormField id="birthDate" label={text.common.birthDate} error={fields.birthDate}>
        {(props) => <Input {...props} name="birthDate" type="date" required autoComplete="bday" className="h-11 text-base" />}
      </FormField>
      {preview.hasAccount && <p className="text-sm text-muted-foreground">{text.signup.existingAccount}</p>}
      <FormField id="password" label={text.common.password} help={text.common.passwordHelp} error={fields.password}>
        {(props) => (
          <Input {...props} name="password" type="password" required minLength={8}
            autoComplete={preview.hasAccount ? "current-password" : "new-password"} className="h-11 text-base" />
        )}
      </FormField>
      {!preview.hasAccount && (
        <FormField id="confirm" label={text.common.confirmPassword} error={fields.confirm}>
          {(props) => <Input {...props} name="confirm" type="password" required autoComplete="new-password" className="h-11 text-base" />}
        </FormField>
      )}
      {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      <Button type="submit" className="h-11 text-base" loading={busy}>
        {busy ? text.common.sending : text.signup.submit}
      </Button>
    </form>
  )
}
