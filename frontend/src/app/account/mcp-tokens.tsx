"use client"

import { Check, Copy } from "lucide-react"
import { useRouter } from "next/navigation"
import { useState, type FormEvent } from "react"
import { toast } from "sonner"
import { FormField, fieldErrors } from "@/components/form-field"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import { createBrowserApiClient } from "@/lib/api/browser"
import { mcpMessages as text } from "@/messages/mcp.pt-BR"

export type AccessToken = {
  id: string
  name: string
  hint: string
  createdAt: string
  expiresAt: string
  lastUsedAt: string | null
  revokedAt: string | null
}

type Created = { id: string; token: string; expiresAt: string }

const VALIDITY = [7, 30, 90, 365]
const dateFormat = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short" })

/** Personal access tokens for MCP clients (task 151): create (shown once), list and revoke. */
export function McpTokens({ tokens, serverUrl, serverName }: { tokens: AccessToken[]; serverUrl: string; serverName: string }) {
  const router = useRouter()
  const [busy, setBusy] = useState(false)
  const [fields, setFields] = useState<Record<string, string>>({})
  const [error, setError] = useState<string | null>(null)
  const [created, setCreated] = useState<Created | null>(null)
  const [revoking, setRevoking] = useState<AccessToken | null>(null)

  async function create(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const element = event.currentTarget
    const form = new FormData(element)
    setBusy(true)
    setError(null)
    setFields({})
    const result = await createBrowserApiClient().post<Created>("/api/me/tokens", {
      name: form.get("name"),
      validityDays: Number(form.get("validityDays")),
    })
    setBusy(false)
    if (!result.ok) {
      setFields(fieldErrors(result.error.fieldErrors))
      return setError(result.error.title)
    }
    element.reset()
    setCreated(result.data)
    router.refresh()
  }

  async function revoke(token: AccessToken) {
    const result = await createBrowserApiClient().delete(`/api/me/tokens/${token.id}`)
    setRevoking(null)
    if (!result.ok) return toast.error(result.error.title)
    toast.success(text.revokedToast)
    router.refresh()
  }

  const [now] = useState(() => Date.now())
  const status = (t: AccessToken) =>
    t.revokedAt ? text.revoked : new Date(t.expiresAt).getTime() <= now ? text.expired : text.active

  return (
    <Card>
      <CardHeader>
        <CardTitle><h2>{text.title}</h2></CardTitle>
        <CardDescription>{text.description}</CardDescription>
      </CardHeader>
      <CardContent className="flex flex-col gap-6">
        <div className="flex flex-col gap-2">
          <span className="text-sm font-medium">{text.serverUrl}</span>
          <CopyField value={serverUrl} label={text.serverUrl} />
        </div>

        <form onSubmit={create} className="flex flex-col gap-4" noValidate>
          <h3 className="text-base font-medium">{text.newToken}</h3>
          <FormField id="tokenName" label={text.name} error={fields.name}>
            {(p) => <Input {...p} name="name" required maxLength={60} placeholder={text.namePlaceholder} className="h-11 text-base" />}
          </FormField>
          <FormField id="tokenValidity" label={text.validity} error={fields.validityDays}>
            {(p) => (
              <select
                {...p}
                name="validityDays"
                defaultValue="90"
                className="h-11 rounded-md border border-input bg-background px-3 text-base focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
              >
                {VALIDITY.map((days) => <option key={days} value={days}>{text.validityOptions[days]}</option>)}
              </select>
            )}
          </FormField>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <Button type="submit" className="h-11 w-full sm:w-auto" disabled={busy}>
            {busy ? text.creating : text.create}
          </Button>
        </form>

        <div className="flex flex-col gap-3">
          <h3 className="text-base font-medium">{text.tokens}</h3>
          {tokens.length === 0 ? (
            <p className="text-sm text-muted-foreground">{text.empty}</p>
          ) : (
            <ul className="flex flex-col divide-y rounded-md border">
              {tokens.map((t) => {
                const label = status(t)
                return (
                  <li key={t.id} className="flex flex-wrap items-center justify-between gap-3 p-3">
                    <div className="flex min-w-0 flex-col gap-1">
                      <span className="flex flex-wrap items-center gap-2">
                        <span className="truncate font-medium">{t.name}</span>
                        <Badge variant={label === text.active ? "secondary" : "outline"}>{label}</Badge>
                      </span>
                      <span className="text-sm text-muted-foreground">
                        {text.endsWith} <code className="font-mono">…{t.hint}</code> · {text.expiresAt}{" "}
                        {dateFormat.format(new Date(t.expiresAt))} · {text.lastUsed}{" "}
                        {t.lastUsedAt ? dateFormat.format(new Date(t.lastUsedAt)) : text.never}
                      </span>
                    </div>
                    {label === text.active && (
                      <Button type="button" variant="outline" className="h-11" onClick={() => setRevoking(t)}>
                        {text.revoke}
                      </Button>
                    )}
                  </li>
                )
              })}
            </ul>
          )}
        </div>
      </CardContent>

      {created && (
        <Dialog open onOpenChange={(open) => !open && setCreated(null)}>
          <DialogContent className="max-h-[90svh] overflow-y-auto sm:max-w-2xl">
            <DialogHeader>
              <DialogTitle>{text.createdTitle}</DialogTitle>
              <DialogDescription>{text.createdWarning}</DialogDescription>
            </DialogHeader>
            <div className="flex min-w-0 flex-col gap-4">
              <CopyField value={created.token} label={text.createdTitle} />
              <div className="flex min-w-0 flex-col gap-2">
                <span className="text-sm font-medium">{text.claudeCode}</span>
                <CopyField
                  multiline
                  label={text.claudeCode}
                  value={`claude mcp add --transport http ${serverName} ${serverUrl} --header "Authorization: Bearer ${created.token}"`}
                />
              </div>
              <div className="flex min-w-0 flex-col gap-2">
                <span className="text-sm font-medium">{text.otherClients}</span>
                <CopyField
                  multiline
                  label={text.otherClients}
                  value={JSON.stringify(
                    { mcpServers: { [serverName]: { type: "http", url: serverUrl, headers: { Authorization: `Bearer ${created.token}` } } } },
                    null,
                    2,
                  )}
                />
              </div>
            </div>
            <DialogFooter>
              <Button type="button" className="h-11" onClick={() => setCreated(null)}>{text.done}</Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      )}

      {revoking && (
        <Dialog open onOpenChange={(open) => !open && setRevoking(null)}>
          <DialogContent>
            <DialogHeader>
              <DialogTitle>{text.revokeTitle}</DialogTitle>
              <DialogDescription>{text.revokeConfirm}</DialogDescription>
            </DialogHeader>
            <DialogFooter>
              <Button type="button" variant="outline" className="h-11" onClick={() => setRevoking(null)}>{text.cancel}</Button>
              <Button type="button" variant="destructive" className="h-11" onClick={() => revoke(revoking)}>{text.revoke}</Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      )}
    </Card>
  )
}

function CopyField({ value, label, multiline = false }: { value: string; label: string; multiline?: boolean }) {
  const [copied, setCopied] = useState(false)

  async function copy() {
    await navigator.clipboard.writeText(value)
    setCopied(true)
    setTimeout(() => setCopied(false), 2000)
  }

  return (
    <div className="flex min-w-0 items-start gap-2">
      <pre
        className={`min-w-0 flex-1 rounded-md border bg-muted px-3 py-2.5 font-mono text-sm ${multiline ? "whitespace-pre-wrap break-all" : "overflow-x-auto"}`}
      >
        {value}
      </pre>
      <Button type="button" variant="outline" className="h-11 shrink-0" onClick={copy} aria-label={`${text.copy}: ${label}`}>
        {copied ? <Check aria-hidden /> : <Copy aria-hidden />}
        <span aria-live="polite">{copied ? text.copied : text.copy}</span>
      </Button>
    </div>
  )
}
