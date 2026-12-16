"use client"

import { Check, Eye, EyeOff, ListChecks, PlugZap, RefreshCw } from "lucide-react"
import { useRouter } from "next/navigation"
import { useEffect, useRef, useState, type FormEvent } from "react"
import { toast } from "sonner"
import { useText } from "@/components/branding-provider"
import { FormField } from "@/components/form-field"
import { useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import { useAction } from "@/lib/use-action"
import { cn } from "@/lib/utils"
import { integrationMessages as text } from "@/messages/integrations.pt-BR"

type Field = { key: string; secret: boolean; required: boolean; kind: "text" | "number" | "url" }
export type Vendor = { code: string; connectorAvailable: boolean; hasTurnstile: boolean; fields: Field[] }
type Run = {
  id: string
  trigger: string
  status: string
  listed: number
  created: number
  deactivated: number
  message: string | null
  startedAt: string
}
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
  errorCode: string | null
}
type Progress = { done: number; total: number }
type RunState = { id: string; status: string; progress: Progress | null; result: RunResult | null; errorCode: string | null }
type AccountInfo = { activeStudents: number | null; activeStudentsCapped: boolean; requestsThisMonth: number | null }
type Category = { code: string; name: string; inactive: boolean }

const dateTime = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" })

/** The four steps of the integration of a school (tasks 120–125): vendor, credential, rules, runs. */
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
          <RulesCard key={`rules-${current.code}`} vendor={current} integration={integration} />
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
  const t = useText()
  const api = useSchoolApi()
  const save = useAction()
  const test = useAction()
  const [visible, setVisible] = useState<Record<string, boolean>>({})
  const [account, setAccount] = useState<AccountInfo | null>(null)

  async function runTest() {
    setAccount(null)
    const info = await test.run(() => api.post<AccountInfo>("/api/school/integration/test", {}), text.testOk)
    if (info) setAccount(info)
  }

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
            const help = field.secret && integration.hasCredential ? text.secretKeep : text.fieldHelp[field.key]
            return (
              <FormField key={field.key} id={id} label={text.fields[field.key] ?? field.key} help={help}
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
                  <Input {...p} name={field.key} inputMode={field.kind === "number" ? "numeric" : field.kind === "url" ? "url" : undefined}
                    type={field.kind === "url" ? "url" : "text"} placeholder={field.kind === "url" ? "https://" : undefined}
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
              onClick={runTest}>
              <PlugZap aria-hidden className={cn(test.pending && "animate-pulse motion-reduce:animate-none")} />{text.test}
            </Button>
          </div>
          <div role="status" aria-live="polite" className="text-sm">
            {account && (
              <p className="flex flex-col gap-1 rounded-md border border-primary/30 bg-primary/5 p-3">
                <span className="font-medium">{text.testOk}</span>
                {account.activeStudents !== null && (
                  <span>{t(account.activeStudentsCapped ? text.testActiveCapped : text.testActive, { count: String(account.activeStudents) })}</span>
                )}
                {account.requestsThisMonth !== null && (
                  <span className="text-muted-foreground">{t(text.testUsage, { count: String(account.requestsThisMonth) })}</span>
                )}
              </p>
            )}
            {test.error && !test.pending && <p className="text-destructive">{test.error}</p>}
          </div>
          {!vendor.connectorAvailable && <p className="text-sm text-muted-foreground">{text.connectorPendingBody}</p>}
        </form>
      </CardContent>
    </Card>
  )
}

function RulesCard({ vendor, integration }: { vendor: Vendor; integration: SchoolIntegration }) {
  const t = useText()
  const api = useSchoolApi()
  const save = useAction()
  const { settings } = integration
  const [selected, setSelected] = useState<string[]>(settings.categories)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const maxAge = String(form.get("maxAge") ?? "").trim()
    await save.run(() => api.put("/api/school/integration/settings", {
      reconciliationEnabled: form.get("reconciliationEnabled") === "on",
      maxAge: maxAge ? Number(maxAge) : null,
      deactivationLimitPct: Number(form.get("deactivationLimitPct")),
      categories: selected,
    }), text.saved)
  }

  return (
    <Card>
      <CardHeader><CardTitle><h2>{text.step.rules}</h2></CardTitle></CardHeader>
      <CardContent>
        <form onSubmit={submit} className="flex flex-col gap-5" noValidate>
          <CategoryPicker vendor={vendor} integration={integration} selected={selected} onChange={setSelected}
            error={save.fieldErrors.categories} />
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
          <Button type="submit" className="h-11 self-start" disabled={save.pending}>{text.save}</Button>
        </form>
      </CardContent>
    </Card>
  )
}

/**
 * The modalities/plans of the vendor that make someone a student (the allowlist). The list is fetched on demand, not on
 * every visit: on EVO's Plus plan each request counts against 100 a day.
 */
function CategoryPicker({ vendor, integration, selected, onChange, error }: {
  vendor: Vendor
  integration: SchoolIntegration
  selected: string[]
  onChange: (codes: string[]) => void
  error?: string
}) {
  const t = useText()
  const api = useSchoolApi()
  const [options, setOptions] = useState<Category[] | null>(null)
  const [loading, setLoading] = useState(false)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [filter, setFilter] = useState("")
  const canLoad = integration.hasCredential && vendor.connectorAvailable

  async function load() {
    setLoading(true)
    setLoadError(null)
    const result = await api.get<Category[]>("/api/school/integration/categories")
    setLoading(false)
    if (result.ok) setOptions(result.data)
    else setLoadError(result.error.title)
  }

  const missing = options ? selected.filter((code) => !options.some((o) => o.code === code)) : []
  const needle = filter.trim().toLocaleLowerCase("pt-BR")
  const visible = (options ?? []).filter((o) => !needle || o.name.toLocaleLowerCase("pt-BR").includes(needle))
  const toggle = (code: string, on: boolean) =>
    onChange(on ? [...selected.filter((c) => c !== code), code] : selected.filter((c) => c !== code))

  return (
    <fieldset className="flex flex-col gap-3" aria-describedby="categories-help categories-count">
      <legend className="font-medium">{t(text.categories)}</legend>
      <p id="categories-help" className="text-sm text-muted-foreground">
        {text.categoriesKind[vendor.code]}: {text.categoriesHelp}
      </p>
      <div className="flex flex-wrap items-center gap-3">
        <Button type="button" variant="outline" className="h-11" disabled={!canLoad || loading} onClick={load}>
          <ListChecks aria-hidden className={cn(loading && "animate-pulse motion-reduce:animate-none")} />
          {options ? text.reloadCategories : text.loadCategories}
        </Button>
        <p id="categories-count" role="status" className={cn("text-sm", selected.length === 0 && "text-destructive")}>
          {selected.length === 0 ? text.categoriesNoneSelected : text.categoriesSelected.replace("{count}", String(selected.length))}
        </p>
      </div>
      {!canLoad && <p className="text-sm text-muted-foreground">{text.categoriesNeedCredential}</p>}
      {loadError && <p role="alert" className="text-sm text-destructive">{loadError}</p>}
      {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      {options && options.length === 0 && <p className="text-sm text-muted-foreground">{text.categoriesEmpty}</p>}
      {options && options.length > 8 && (
        <FormField id="categories-filter" label={text.categoriesSearch}>
          {(p) => <Input {...p} type="search" value={filter} onChange={(e) => setFilter(e.target.value)} className="h-11 text-base" />}
        </FormField>
      )}
      {options && (missing.length > 0 || visible.length > 0) && (
        <ul className="max-h-80 overflow-y-auto rounded-md border">
          {missing.map((code) => (
            <li key={`missing-${code}`} className="border-t first:border-t-0">
              <label className="flex min-h-11 items-center gap-3 px-3 py-2">
                <input type="checkbox" checked onChange={() => toggle(code, false)} className="size-5" />
                <span className="flex flex-col">
                  <span className="break-words">{code}</span>
                  <span className="text-sm text-destructive">{text.categoryMissing}</span>
                </span>
              </label>
            </li>
          ))}
          {visible.map((option) => (
            <li key={option.code} className="border-t first:border-t-0">
              <label className="flex min-h-11 items-center gap-3 px-3 py-2 hover:bg-muted">
                <input type="checkbox" checked={selected.includes(option.code)} className="size-5"
                  onChange={(e) => toggle(option.code, e.target.checked)} />
                <span className="flex flex-wrap items-center gap-2">
                  <span className="break-words">{option.name}</span>
                  {option.inactive && <Badge variant="secondary">{text.categoryInactive}</Badge>}
                </span>
              </label>
            </li>
          ))}
        </ul>
      )}
    </fieldset>
  )
}

function RunsCard({ integration }: { integration: SchoolIntegration }) {
  const t = useText()
  const api = useSchoolApi()
  const router = useRouter()
  const run = useAction()
  const resume = useAction()
  const [result, setResult] = useState<RunResult | null>(null)
  const [following, setFollowing] = useState<{ progress: Progress | null } | null>(null)
  const [confirming, setConfirming] = useState(false)
  const alive = useRef(true)
  const lastBlocked = integration.runs.find((r) => r.status === "blocked")
  const canRun = integration.hasCredential && integration.connectorAvailable
  const busy = run.pending || following !== null

  useEffect(() => {
    alive.current = true
    return () => {
      alive.current = false
    }
  }, [])

  /** The run goes on in the server; this follows it until it ends (a Tecnofit listing takes minutes). */
  async function follow(id: string): Promise<RunState | null> {
    while (alive.current) {
      await new Promise((resolve) => setTimeout(resolve, 1500))
      const state = await api.get<RunState>(`/api/school/integration/runs/${id}`)
      if (!state.ok) return null
      if (state.data.status !== "running") return state.data
      if (alive.current) setFollowing({ progress: state.data.progress })
    }
    return null
  }

  async function execute(apply: boolean) {
    setConfirming(false)
    setResult(null)
    const started = await run.run(() => api.post<{ id: string }>("/api/school/integration/runs", { apply }))
    if (!started) return
    setFollowing({ progress: null })
    const state = await follow(started.id)
    if (!alive.current) return
    setFollowing(null)
    router.refresh()
    if (!state) return void toast.error(text.runLost)
    if (!state.result) return void toast.error(state.errorCode ? (text.runErrors[state.errorCode] ?? text.runError) : text.runError)
    setResult(state.result)
    if (state.result.status === "applied") toast.success(text.applied)
    if (state.result.status === "failed") toast.error(text.failed)
    if (state.result.status === "blocked") toast.error(text.blocked)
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
          <Button variant="outline" className="h-11" disabled={!canRun || busy} onClick={() => execute(false)}>
            <RefreshCw aria-hidden className={cn(busy && "animate-spin motion-reduce:animate-none")} />{text.preview}
          </Button>
          {preview && (
            <Button className="h-11" disabled={busy || integration.status === "paused"}
              onClick={() => (preview.deactivate.length > 0 ? setConfirming(true) : execute(true))}>
              {text.apply}
            </Button>
          )}
        </div>

        <div role="status" aria-live="polite" className="text-sm">
          {following && (
            <p className="flex flex-col gap-1 rounded-md border p-3">
              <span>{text.running}</span>
              {following.progress && following.progress.total > 0 && (
                <span className="tabular-nums text-muted-foreground">
                  {text.runningProgress.replace("{done}", String(following.progress.done)).replace("{total}", String(following.progress.total))}
                </span>
              )}
            </p>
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
                        <span className="flex flex-col items-start gap-1">
                          <Badge variant={r.status === "failed" || r.status === "blocked" ? "destructive" : "outline"}>
                            {text.runStatus[r.status] ?? r.status}
                          </Badge>
                          {r.status === "failed" && r.message && (
                            <span className="text-xs text-muted-foreground">{text.runErrors[r.message] ?? text.runError}</span>
                          )}
                        </span>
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
  if (result.status === "failed")
    return (
      <p role="alert" className="text-sm text-destructive">
        {text.failed} {result.errorCode && text.runErrors[result.errorCode]}
      </p>
    )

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
