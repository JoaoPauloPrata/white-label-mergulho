"use client"

import Link from "next/link"
import { useState, type FormEvent } from "react"
import { FormField, fieldErrors } from "@/components/form-field"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { createApiClient } from "@/lib/api/client"
import { accessMessages } from "@/messages/access.pt-BR"

const text = accessMessages

export function ResetForm() {
  const [done, setDone] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [fields, setFields] = useState<Record<string, string>>({})

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    if (form.get("newPassword") !== form.get("confirm")) {
      setFields({ confirm: text.common.passwordsDiffer })
      return
    }

    setBusy(true)
    setError(null)
    setFields({})
    const result = await createApiClient().post("/api/password-reset", {
      email: form.get("email"),
      code: form.get("code"),
      newPassword: form.get("newPassword"),
    })
    setBusy(false)
    if (!result.ok) {
      setFields(fieldErrors(result.error.fieldErrors))
      return setError(result.error.title)
    }
    setDone(true)
  }

  if (done)
    return (
      <div className="flex flex-col gap-4">
        <p role="status" className="text-base">{text.reset.done}</p>
        <Button render={<Link href="/login" />} className="h-11">{text.common.goToLogin}</Button>
      </div>
    )

  return (
    <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
      <p className="text-base text-muted-foreground">{text.reset.description}</p>
      <FormField id="email" label={text.common.email}>
        {(props) => <Input {...props} name="email" type="email" inputMode="email" autoComplete="email" required className="h-11 text-base" />}
      </FormField>
      <FormField id="code" label={text.common.code} help={text.common.codeHelp}>
        {(props) => (
          <Input {...props} name="code" required autoComplete="one-time-code" autoCapitalize="characters" spellCheck={false}
            className="h-11 font-mono text-base uppercase" />
        )}
      </FormField>
      <FormField id="newPassword" label={text.common.newPassword} help={text.common.passwordHelp} error={fields.newPassword}>
        {(props) => <Input {...props} name="newPassword" type="password" minLength={8} required autoComplete="new-password" className="h-11 text-base" />}
      </FormField>
      <FormField id="confirm" label={text.common.confirmPassword} error={fields.confirm}>
        {(props) => <Input {...props} name="confirm" type="password" required autoComplete="new-password" className="h-11 text-base" />}
      </FormField>
      {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      <Button type="submit" className="h-11 text-base" disabled={busy}>
        {busy ? text.common.sending : text.reset.submit}
      </Button>
      <Link href="/login" className="text-sm underline underline-offset-4">{text.common.back}</Link>
    </form>
  )
}
