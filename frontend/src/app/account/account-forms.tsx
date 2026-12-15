"use client"

import { useRouter } from "next/navigation"
import { useState, type FormEvent } from "react"
import { toast } from "sonner"
import { FormField, fieldErrors } from "@/components/form-field"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { createBrowserApiClient } from "@/lib/api/browser"
import { accessMessages } from "@/messages/access.pt-BR"

export type MyProfile = {
  fullName: string
  email: string | null
  cpf: string | null
  phone: string | null
  birthDate: string | null
  isComplete: boolean
  mustChangePassword: boolean
}

const text = accessMessages

export function AccountForms({ profile, forced }: { profile: MyProfile; forced: "password" | "profile" | null }) {
  return (
    <div className="flex flex-col gap-6">
      {forced !== "password" && <ProfileForm profile={profile} completing={forced === "profile"} />}
      {forced !== "profile" && <PasswordForm />}
    </div>
  )
}

function ProfileForm({ profile, completing }: { profile: MyProfile; completing: boolean }) {
  const router = useRouter()
  const [busy, setBusy] = useState(false)
  const [fields, setFields] = useState<Record<string, string>>({})
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    setBusy(true)
    setError(null)
    setFields({})
    const result = await createBrowserApiClient().put("/api/me/profile", {
      fullName: form.get("fullName"),
      cpf: form.get("cpf") || null,
      phone: form.get("phone") || null,
      birthDate: form.get("birthDate") || null,
    })
    setBusy(false)
    if (!result.ok) {
      setFields(fieldErrors(result.error.fieldErrors))
      return setError(result.error.title)
    }
    toast.success(text.account.profileSaved)
    router.push(completing ? "/" : "/account")
    router.refresh()
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle><h2>{text.account.profile}</h2></CardTitle>
        <CardDescription>{text.account.profileHelp}</CardDescription>
      </CardHeader>
      <CardContent>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          <FormField id="fullName" label={text.common.fullName} error={fields.fullName}>
            {(p) => <Input {...p} name="fullName" required autoComplete="name" defaultValue={profile.fullName} className="h-11 text-base" />}
          </FormField>
          <FormField id="cpf" label={text.common.cpf} error={fields.cpf}>
            {(p) => <Input {...p} name="cpf" required={completing} inputMode="numeric" defaultValue={formatCpf(profile.cpf)} placeholder="000.000.000-00" className="h-11 text-base" />}
          </FormField>
          <FormField id="phone" label={text.common.phone} error={fields.phone}>
            {(p) => <Input {...p} name="phone" type="tel" required={completing} inputMode="tel" autoComplete="tel" defaultValue={formatPhone(profile.phone)} placeholder="(00) 00000-0000" className="h-11 text-base" />}
          </FormField>
          <FormField id="birthDate" label={text.common.birthDate} error={fields.birthDate}>
            {(p) => <Input {...p} name="birthDate" type="date" required={completing} autoComplete="bday" defaultValue={profile.birthDate ?? ""} className="h-11 text-base" />}
          </FormField>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <Button type="submit" className="h-11 self-start px-6" disabled={busy}>
            {busy ? text.common.saving : completing ? text.common.continue : text.common.save}
          </Button>
        </form>
      </CardContent>
    </Card>
  )
}

function PasswordForm() {
  const router = useRouter()
  const [busy, setBusy] = useState(false)
  const [fields, setFields] = useState<Record<string, string>>({})
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const formElement = event.currentTarget
    const form = new FormData(formElement)
    if (form.get("newPassword") !== form.get("confirm")) {
      setFields({ confirm: text.common.passwordsDiffer })
      return
    }
    setBusy(true)
    setError(null)
    setFields({})
    const result = await createBrowserApiClient().post("/api/me/password", {
      currentPassword: form.get("currentPassword"),
      newPassword: form.get("newPassword"),
    })
    setBusy(false)
    if (!result.ok) {
      setFields(fieldErrors(result.error.fieldErrors))
      return setError(result.error.title)
    }
    formElement.reset()
    toast.success(text.account.passwordChanged)
    router.refresh()
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle><h2>{text.account.passwordTitle}</h2></CardTitle>
      </CardHeader>
      <CardContent>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          <FormField id="currentPassword" label={text.common.currentPassword}>
            {(p) => <Input {...p} name="currentPassword" type="password" required autoComplete="current-password" className="h-11 text-base" />}
          </FormField>
          <FormField id="newPassword" label={text.common.newPassword} help={text.common.passwordHelp} error={fields.newPassword}>
            {(p) => <Input {...p} name="newPassword" type="password" required minLength={8} autoComplete="new-password" className="h-11 text-base" />}
          </FormField>
          <FormField id="confirm" label={text.common.confirmPassword} error={fields.confirm}>
            {(p) => <Input {...p} name="confirm" type="password" required autoComplete="new-password" className="h-11 text-base" />}
          </FormField>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <Button type="submit" className="h-11 self-start px-6" disabled={busy}>
            {busy ? text.common.saving : text.account.changePassword}
          </Button>
        </form>
      </CardContent>
    </Card>
  )
}

function formatCpf(cpf: string | null): string {
  return cpf ? cpf.replace(/(\d{3})(\d{3})(\d{3})(\d{2})/, "$1.$2.$3-$4") : ""
}

function formatPhone(phone: string | null): string {
  if (!phone) return ""
  return phone.length === 11
    ? phone.replace(/(\d{2})(\d{5})(\d{4})/, "($1) $2-$3")
    : phone.replace(/(\d{2})(\d{4})(\d{4})/, "($1) $2-$3")
}
