"use client"

import { Check, Eye, EyeOff, PlugZap, RefreshCw } from "lucide-react"
import { useState, type FormEvent } from "react"
import { toast } from "sonner"
import { useText } from "@/components/branding-provider"
import { FormField } from "@/components/form-field"
import { useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import { Textarea } from "@/components/ui/textarea"
import { useAction } from "@/lib/use-action"
import { cn } from "@/lib/utils"
import { integrationMessages as text } from "@/messages/integrations.pt-BR"

type Field = { key: string; secret: boolean; required: boolean; kind: "text" | "number" }
export type Vendor = { code: string; connectorAvailable: boolean; hasTurnstile: boolean; fields: Field[] }
type Run = { id: string; trigger: string; status: string; listed: number; created: number; deactivated: number; startedAt: string }
export type SchoolIntegration = {
  vendor: string | null
  status: "active" | "paused" | null
  pausedReason: string | null
  hasCredential: boolean
  credentialUpdatedAt: string | null
  publicFields: Record<string, string>
  settings: { reconciliationEnabled: boolean; maxAge: number | null; deactivationLimitPct: number; categories: string[] }
  connectorAvailable: boolean
  runs: Run[]
}
type Item = { name: string; reason: string | null }
type RunResult = {
  status: "previewed" | "applied" | "failed" | "blocked"
  listed: number
  managedActive: number
  limitPct: number
  create: Item[]
  deactivate: Item[]
  ignored: Item[]
  unchanged: number
  linked: number
}

const dateTime = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" })

/** The four steps of the integration of a school (tasks 120, 121): vendor, credential, rules, runs. */
export function IntegrationView({ vendors, integration }: { vendors: Vendor[]; integration: SchoolIntegration }) {
  const t = useText()
  const api = useSchoolApi()
  const vendorAction = useAction()
  const [changingTo, setChangingTo] = useState<string | null>(null)
  const [disconnecting, setDisconnecting] = useState(false)
  const current = vendors.find((v) => v.code === integration.vendor) ?? null

  async function selectVendor(code: string) {
    setChangingTo(null)
    await vendorAction.run(() => api.put("/api/school/integration/vendor", { vendor: code }), text.saved)
  }

  function choose(code: string) {
    if (code === integration.vendor) return
    // Switching discards the credential and rules: confirm only when there is something to lose.
    if (integration.vendor && (integration.hasCredential || integration.runs.length > 0)) setChangingTo(code)
    else void selectVendor(code)
  }

  return (
    <div className="flex min-w-0 flex-col gap-6">
      <Card>
        <CardHeader>
          <CardTitle><h2>{text.step.vendor}</h2></CardTitle>
          <CardDescription>{text.vendorHelp}</CardDescription>
        </CardHeader>
        <CardContent>
          <ul className="grid gap-3 sm:grid-cols-2" aria-label={text.step.vendor}>
            {vendors.map((vendor) => {
              const selected = vendor.code === integration.vendor
              return (
                <li key={vendor.code}>
                  <button type="button" aria-pressed={selected} disabled={vendorAction.pending}
                    onClick={() => choose(vendor.code)}
                    className={cn(
                      "flex min-h-16 w-full flex-col items-start gap-1 rounded-lg border p-4 text-left transition-colors",
                      "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-60",
                      selected ? "border-primary bg-primary/5" : "hover:bg-muted",
                    )}>
                    <span className="flex w-full items-center justify-between gap-2 font-medium">
                      {text.vendors[vendor.code] ?? vendor.code}
                      {selected && <Badge><Check aria-hidden />{text.selected}</Badge>}
                    </span>
                    <span className="text-sm text-muted-foreground">{text.vendorHint[vendor.code]}</span>
                    {!vendor.connectorAvailable && <Badge variant="secondary">{text.connectorPending}</Badge>}
                  </button>
                </li>
              )
            })}
          </ul>
        </CardContent>
      </Card>

      {current && (
        <>
          <CredentialCard key={`${current.code}-${integration.credentialUpdatedAt}`} vendor={current} integration={integration} />
          <RulesCard key={`rules-${current.code}`} integration={integration} />
          <RunsCard integration={integration} />
          <div>
            <Button variant="destructive" className="h-11" onClick={() => setDisconnecting(true)}>{text.disconnect}</Button>
          </div>
        </>
      )}

      <ConfirmDialog open={changingTo !== null} title={text.changeVendorTitle} body={text.changeVendorBody}
        confirm={text.change} onCancel={() => setChangingTo(null)} onConfirm={() => changingTo && selectVendor(changingTo)} />
      <ConfirmDialog open={disconnecting} title={text.disconnectTitle} body={t(text.disconnectBody)} confirm={text.disconnect}
        destructive onCancel={() => setDisconnecting(false)}
        onConfirm={async () => {
          setDisconnecting(false)
          await vendorAction.run(() => api.delete("/api/school/integration"), text.disconnected)
        }} />
    </div>
  )
}

function CredentialCard({ vendor, integration }: { vendor: Vendor; integration: SchoolIntegration }) {
  const api = useSchoolApi()
  const save = useAction()
  const test = useAction()
  const [visible, setVisible] = useState<Record<string, boolean>>({})

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const formElement = event.currentTarget
    const form = new FormData(formElement)
    const fields = Object.fromEntries(vendor.fields.map((f) => [f.key, String(form.get(f.key) ?? "")]))
    const done = await save.run(() => api.put("/api/school/integration/credential", { fields }), text.saved)
    // Secrets never stay in the page after saving.
    if (done !== undefined) formElement.reset()
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle><h2>{text.step.credential}</h2></CardTitle>
        <CardDescription>
          {text.vendorHint[vendor.code]} {text.credentialHelp}
        </CardDescription>
      </CardHeader>
      <CardContent className="flex flex-col gap-4">
        <p className="text-sm" role="status">
          {integration.hasCredential && integration.credentialUpdatedAt
            ? text.credentialSaved.replace("{date}", dateTime.format(new Date(integration.credentialUpdatedAt)))
            : text.noCredential}
        </p>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          {vendor.fields.map((field) => {
            const id = `credential-${field.key}`
            const shown = visible[field.key] ?? false
            const keepHint = field.secret && integration.hasCredential ? text.secretKeep : undefined
            return (
              <FormField key={field.key} id={id} label={text.fields[field.key] ?? field.key} help={keepHint}
                error={save.fieldErrors[field.key]}>
                {(p) => field.secret ? (
                  <div className="flex gap-2">
                    <Input {...p} name={field.key} type={shown ? "text" : "password"} autoComplete="off" spellCheck={false}
                      required={field.required && !integration.hasCredential} maxLength={500} className="h-11 flex-1 text-base" />
                    <Button type="button" variant="outline" className="h-11" aria-pressed={shown} aria-controls={id}
                      onClick={() => setVisible((v) => ({ ...v, [field.key]: !shown }))}>
                      {shown ? <EyeOff aria-hidden /> : <Eye aria-hidden />}
                      {shown ? text.hide : text.show}
                    </Button>
                  </div>
                ) : (
                  <Input {...p} name={field.key} inputMode={field.kind === "number" ? "numeric" : undefined}
                    defaultValue={integration.publicFields[field.key] ?? ""} required={field.required} maxLength={500}
                    className="h-11 text-base" />
                )}
              </FormField>
            )
          })}
          <div className="flex flex-wrap gap-3">
            <Button type="submit" className="h-11" disabled={save.pending}>{text.save}</Button>
            <Button type="button" variant="outline" className="h-11"
              disabled={test.pending || !integration.hasCredential || !vendor.connectorAvailable}
              onClick={() => test.run(() => api.post("/api/school/integration/test", {}), text.testOk)}>
              <PlugZap aria-hidden />{text.test}
            </Button>
          </div>
          {!vendor.connectorAvailable && <p className="text-sm text-muted-foreground">{text.connectorPendingBody}</p>}
        </form>
      </CardContent>
    </Card>
  )
}

function RulesCard({ integration }: { integration: SchoolIntegration }) {
  const t = useText()
  const api = useSchoolApi()
  const save = useAction()
  const { settings } = integration

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const maxAge = String(form.get("maxAge") ?? "").trim()
    await save.run(() => api.put("/api/school/integration/settings", {
      reconciliationEnabled: form.get("reconciliationEnabled") === "on",
      maxAge: maxAge ? Number(maxAge) : null,
      deactivationLimitPct: Number(form.get("deactivationLimitPct")),
      categories: String(form.get("categories") ?? "").split("\n").map((c) => c.trim()).filter(Boolean),
    }), text.saved)
  }

  return (
    <Card>
      <CardHeader><CardTitle><h2>{text.step.rules}</h2></CardTitle></CardHeader>
      <CardContent>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          <label className="flex min-h-11 items-start gap-3">
            <input type="checkbox" name="reconciliationEnabled" defaultChecked={settings.reconciliationEnabled}
              disabled={!integration.hasCredential} className="mt-1 size-5" />
            <span className="flex flex-col">
              <span>{text.reconciliation}</span>
              <span className="text-sm text-muted-foreground">{t(text.reconciliationHelp)}</span>
            </span>
          </label>
          <div className="grid gap-4 sm:grid-cols-2">
            <FormField id="rules-max-age" label={t(text.maxAge)} help={text.maxAgeHelp} error={save.fieldErrors.maxAge}>
              {(p) => <Input {...p} name="maxAge" type="number" min={1} max={120} inputMode="numeric"
                defaultValue={settings.maxAge ?? ""} className="h-11 text-base" />}
            </FormField>
            <FormField id="rules-limit" label={text.limit} help={text.limitHelp} error={save.fieldErrors.deactivationLimitPct}>
              {(p) => <Input {...p} name="deactivationLimitPct" type="number" min={1} max={100} inputMode="numeric" required
                defaultValue={settings.deactivationLimitPct} className="h-11 text-base" />}
            </FormField>
          </div>
          <FormField id="rules-categories" label={text.categories} help={t(text.categoriesHelp)} error={save.fieldErrors.categories}>
            {(p) => <Textarea {...p} name="categories" rows={3} defaultValue={settings.categories.join("\n")} className="text-base" />}
          </FormField>
          <Button type="submit" className="h-11 self-start" disabled={save.pending}>{text.save}</Button>
        </form>
      </CardContent>
    </Card>
  )
}

function RunsCard({ integration }: { integration: SchoolIntegration }) {
  const t = useText()
  const api = useSchoolApi()
  const run = useAction()
  const resume = useAction()
  const [result, setResult] = useState<RunResult | null>(null)
  const [confirming, setConfirming] = useState(false)
  const lastBlocked = integration.runs.find((r) => r.status === "blocked")
  const canRun = integration.hasCredential && integration.connectorAvailable

  async function execute(apply: boolean) {
    setConfirming(false)
    const data = await run.run(() => api.post<RunResult>("/api/school/integration/runs", { apply }))
    if (!data) return
    setResult(data)
    if (data.status === "applied") toast.success(text.applied)
    if (data.status === "failed") toast.error(text.failed)
    if (data.status === "blocked") toast.error(text.blocked)
  }

  const preview = result?.status === "previewed" ? result : null

  return (
    <Card>
      <CardHeader><CardTitle><h2>{text.step.runs}</h2></CardTitle></CardHeader>
      <CardContent className="flex flex-col gap-4">
        {integration.status === "paused" && (
          <div role="alert" className="flex flex-col gap-3 rounded-lg border border-destructive/40 bg-destructive/5 p-4">
            <p className="font-medium">{text.pausedTitle}</p>
            <p className="text-sm">
              {integration.pausedReason === "deactivationLimit" && lastBlocked
                ? t(text.pausedLimit, { count: String(lastBlocked.deactivated), limit: String(integration.settings.deactivationLimitPct) })
                : text.pausedGeneric}
            </p>
            <Button className="h-11 self-start" disabled={resume.pending}
              onClick={() => resume.run(() => api.post("/api/school/integration/resume", {}), text.resumed)}>
              {text.resume}
            </Button>
          </div>
        )}

        <div className="flex flex-wrap gap-3">
          <Button variant="outline" className="h-11" disabled={!canRun || run.pending} onClick={() => execute(false)}>
            <RefreshCw aria-hidden className={cn(run.pending && "animate-spin motion-reduce:animate-none")} />{text.preview}
          </Button>
          {preview && (
            <Button className="h-11" disabled={run.pending || integration.status === "paused"}
              onClick={() => (preview.deactivate.length > 0 ? setConfirming(true) : execute(true))}>
              {text.apply}
            </Button>
          )}
        </div>

        {result && <ResultView result={result} />}

        <section aria-labelledby="runs-title" className="flex flex-col gap-2">
          <h3 id="runs-title" className="font-medium">{text.runsTitle}</h3>
          {integration.runs.length === 0 ? (
            <p className="text-sm text-muted-foreground">{text.noRuns}</p>
          ) : (
            <div className="overflow-x-auto rounded-md border">
              <table className="w-full text-sm">
                <thead className="text-left text-muted-foreground">
                  <tr>
                    <th className="px-3 py-2 font-medium">{text.columns.when}</th>
                    <th className="px-3 py-2 font-medium">{text.columns.kind}</th>
                    <th className="px-3 py-2 font-medium">{text.columns.status}</th>
                    <th className="px-3 py-2 text-right font-medium">{text.columns.created}</th>
                    <th className="px-3 py-2 text-right font-medium">{text.columns.deactivated}</th>
                  </tr>
                </thead>
                <tbody>
                  {integration.runs.map((r) => (
                    <tr key={r.id} className="border-t">
                      <td className="whitespace-nowrap px-3 py-2 tabular-nums">{dateTime.format(new Date(r.startedAt))}</td>
                      <td className="px-3 py-2">{text.runTrigger[r.trigger] ?? r.trigger}</td>
                      <td className="px-3 py-2">
                        <Badge variant={r.status === "failed" || r.status === "blocked" ? "destructive" : "outline"}>
                          {text.runStatus[r.status] ?? r.status}
                        </Badge>
                      </td>
                      <td className="px-3 py-2 text-right tabular-nums">{r.created}</td>
                      <td className="px-3 py-2 text-right tabular-nums">{r.deactivated}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      </CardContent>

      <ConfirmDialog open={confirming} title={text.applyTitle}
        body={t(text.applyBody, { create: String(preview?.create.length ?? 0), deactivate: String(preview?.deactivate.length ?? 0) })}
        confirm={text.apply} onCancel={() => setConfirming(false)} onConfirm={() => execute(true)} />
    </Card>
  )
}

function ResultView({ result }: { result: RunResult }) {
  if (result.status === "failed") return <p role="alert" className="text-sm text-destructive">{text.failed}</p>

  const summary = text.summary
    .replace("{listed}", String(result.listed)).replace("{create}", String(result.create.length))
    .replace("{deactivate}", String(result.deactivate.length)).replace("{unchanged}", String(result.unchanged))
    .replace("{ignored}", String(result.ignored.length))

  return (
    <section aria-labelledby="result-title" className="flex flex-col gap-3 rounded-lg border p-4">
      <h3 id="result-title" className="font-medium">{result.status === "previewed" ? text.previewTitle : text.resultTitle}</h3>
      {result.status === "blocked" && <p role="alert" className="text-sm text-destructive">{text.blocked}</p>}
      <p className="text-sm text-muted-foreground">{summary}</p>
      <div className="grid gap-4 md:grid-cols-3">
        <Bucket title={text.bucketCreate} items={result.create} />
        <Bucket title={text.bucketDeactivate} items={result.deactivate} />
        <Bucket title={text.bucketIgnored} items={result.ignored} />
      </div>
    </section>
  )
}

function Bucket({ title, items }: { title: string; items: Item[] }) {
  return (
    <div className="flex min-w-0 flex-col gap-2">
      <h4 className="text-sm font-medium">{title} <span className="tabular-nums text-muted-foreground">({items.length})</span></h4>
      {items.length === 0 ? (
        <p className="text-sm text-muted-foreground">{text.emptyBucket}</p>
      ) : (
        <ul className="max-h-64 overflow-y-auto rounded-md border text-sm">
          {items.map((item, i) => (
            <li key={`${item.name}-${i}`} className="flex flex-col border-t px-3 py-2 first:border-t-0">
              <span className="break-words">{item.name}</span>
              {item.reason && <span className="text-muted-foreground">{text.reasons[item.reason] ?? item.reason}</span>}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

function ConfirmDialog({ open, title, body, confirm, destructive, onCancel, onConfirm }: {
  open: boolean
  title: string
  body: string
  confirm: string
  destructive?: boolean
  onCancel: () => void
  onConfirm: () => void
}) {
  return (
    <Dialog open={open} onOpenChange={(next) => !next && onCancel()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{body}</DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <Button variant="outline" className="h-11" onClick={onCancel}>{text.cancel}</Button>
          <Button variant={destructive ? "destructive" : "default"} className="h-11" onClick={onConfirm}>{confirm}</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
