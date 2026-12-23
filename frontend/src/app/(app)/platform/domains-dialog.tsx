"use client"

import { CheckCircle2, Clock, Copy, Star } from "lucide-react"
import { useEffect, useState, type FormEvent } from "react"
import { toast } from "sonner"
import { FormField } from "@/components/form-field"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import { LoadingState } from "@/components/ui/spinner"
import { createBrowserApiClient } from "@/lib/api/browser"
import { useAction } from "@/lib/use-action"
import { platformMessages } from "@/messages/platform.pt-BR"

const text = platformMessages.domains

type TenantDomain = { host: string; isCustom: boolean; isPrimary: boolean; status: "serving" | "pending" }
type DnsRecord = { type: string; name: string; value: string; purpose: "routing" | "ownership" }
type DomainStatus = { host: string; ready: boolean; records: DnsRecord[] }

/**
 * Custom domains of one client (task 014): add the client's own domain, show the DNS records it needs, check the
 * DNS, choose the primary address and remove the others. The API registers the domain at the hosting provider.
 */
export function DomainsDialog({ tenantId, tenantName, onClose }: { tenantId: string; tenantName: string; onClose: () => void }) {
  const api = createBrowserApiClient()
  const action = useAction()
  const [domains, setDomains] = useState<TenantDomain[] | null>(null)
  const [loadFailed, setLoadFailed] = useState(false)
  const [status, setStatus] = useState<DomainStatus | null>(null)
  const [removing, setRemoving] = useState<string | null>(null)
  const [checking, setChecking] = useState<string | null>(null)
  const base = `/api/platform/tenants/${tenantId}/domains`

  // Bumped after every change, to read the list again.
  const [version, setVersion] = useState(0)
  const load = () => setVersion((v) => v + 1)

  useEffect(() => {
    let active = true
    createBrowserApiClient().get<TenantDomain[]>(base).then((result) => {
      if (!active) return
      if (result.ok) setDomains(result.data)
      else setLoadFailed(true)
    })
    return () => { active = false }
  }, [base, version])

  async function add(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    const host = new FormData(form).get("host")
    const added = await action.run(() => api.post<DomainStatus>(base, { host }), text.added, "add")
    if (!added) return
    form.reset()
    setStatus(added)
    load()
  }

  async function check(host: string) {
    setChecking(host)
    const checked = await action.run(() => api.post<DomainStatus>(`${base}/${host}/check`), undefined, `check:${host}`)
    setChecking(null)
    if (!checked) return
    setStatus(checked)
    if (checked.ready) toast.success(text.ready)
    else toast.info(text.notReady)
    load()
  }

  async function makePrimary(host: string) {
    // 204 on success: run() resolves to undefined either way, and reading the list again is harmless.
    await action.run(() => api.post(`${base}/${host}/primary`), text.primaryChanged, `primary:${host}`)
    load()
  }

  async function remove(host: string) {
    setRemoving(null)
    await action.run(() => api.delete(`${base}/${host}`), text.removed, `remove:${host}`)
    if (status?.host === host) setStatus(null)
    load()
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90svh] overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>{text.title.replace("{name}", tenantName)}</DialogTitle>
          <DialogDescription>{text.description}</DialogDescription>
        </DialogHeader>

        {domains === null ? (loadFailed
          ? <p role="alert" className="text-sm text-muted-foreground">{text.loadError}</p>
          : <LoadingState className="min-h-24" label={text.loading} />
        ) : (
          <ul aria-label={text.listLabel} className="flex flex-col gap-2">
            {domains.map((domain) => (
              <li key={domain.host} className="flex min-w-0 flex-col gap-3 rounded-lg border p-3">
                <div className="flex min-w-0 flex-wrap items-center gap-2">
                  <span className="min-w-0 flex-1 basis-48 break-all font-mono text-sm">{domain.host}</span>
                  {domain.isPrimary && (
                    <Badge variant="info"><Star aria-hidden />{text.primary}</Badge>
                  )}
                  {domain.status === "serving" ? (
                    <Badge variant="success"><CheckCircle2 aria-hidden />{text.serving}</Badge>
                  ) : (
                    <Badge variant="warning"><Clock aria-hidden />{text.pending}</Badge>
                  )}
                </div>
                <p className="text-sm text-muted-foreground">{domain.isCustom ? text.custom : text.platform}</p>

                {removing === domain.host ? (
                  <div role="group" className="flex flex-wrap items-center gap-2">
                    <span className="min-w-0 flex-1 basis-48 text-sm">{text.removeConfirm.replace("{host}", domain.host)}</span>
                    <Button variant="outline" className="h-11" onClick={() => setRemoving(null)}>{text.cancel}</Button>
                    <Button variant="destructive" className="h-11" loading={action.isPending(`remove:${domain.host}`)} disabled={action.pending} onClick={() => remove(domain.host)}>
                      {text.remove}
                    </Button>
                  </div>
                ) : (
                  <div className="flex flex-wrap gap-2">
                    {domain.isCustom && (
                      <Button variant="outline" className="h-11" loading={action.isPending(`check:${domain.host}`)} disabled={action.pending} onClick={() => check(domain.host)}>
                        {checking === domain.host ? text.checking : text.check}<span className="sr-only">: {domain.host}</span>
                      </Button>
                    )}
                    {!domain.isPrimary && domain.status === "serving" && (
                      <Button variant="outline" className="h-11" loading={action.isPending(`primary:${domain.host}`)} disabled={action.pending} onClick={() => makePrimary(domain.host)}>
                        {text.makePrimary}<span className="sr-only">: {domain.host}</span>
                      </Button>
                    )}
                    {!domain.isPrimary && (
                      <Button variant="ghost" className="h-11" disabled={action.pending} onClick={() => setRemoving(domain.host)}>
                        {text.remove}<span className="sr-only">: {domain.host}</span>
                      </Button>
                    )}
                  </div>
                )}
              </li>
            ))}
          </ul>
        )}

        {status && <DnsRecords status={status} />}

        <form onSubmit={add} className="flex flex-col gap-3" noValidate>
          <FormField id="domain-host" label={text.addLabel} help={text.addHelp} error={action.fieldErrors.host}>
            {(p) => <Input {...p} name="host" required inputMode="url" autoComplete="off" spellCheck={false}
              placeholder="app.escola.com.br" className="h-11 font-mono text-base" />}
          </FormField>
          <Button type="submit" className="h-11 self-start" loading={action.isPending("add")} disabled={action.pending}>
            {action.isPending("add") ? text.adding : text.add}
          </Button>
        </form>
      </DialogContent>
    </Dialog>
  )
}

function DnsRecords({ status }: { status: DomainStatus }) {
  if (status.records.length === 0) return null

  return (
    <section aria-labelledby="dns-title" className="flex flex-col gap-3 rounded-lg bg-muted p-4">
      <div className="flex flex-col gap-1">
        <h3 id="dns-title" className="font-medium">{text.dnsTitle.replace("{host}", status.host)}</h3>
        <p role="status" className="text-sm text-muted-foreground">{status.ready ? text.ready : text.dnsHelp}</p>
      </div>
      <ul className="flex flex-col gap-2">
        {status.records.map((record) => (
          <li key={`${record.type}-${record.name}-${record.value}`} className="flex min-w-0 flex-col gap-2 rounded-md bg-card p-3">
            <p className="text-sm text-muted-foreground">{text[record.purpose]}</p>
            <dl className="grid min-w-0 grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-sm">
              <dt className="text-muted-foreground">{text.type}</dt>
              <dd className="font-mono">{record.type}</dd>
              <dt className="text-muted-foreground">{text.name}</dt>
              <dd className="break-all font-mono">{record.name}</dd>
              <dt className="text-muted-foreground">{text.value}</dt>
              <dd className="break-all font-mono">{record.value}</dd>
            </dl>
            <Button variant="outline" className="h-11 self-start" onClick={async () => {
              await navigator.clipboard.writeText(record.value)
              toast.success(text.copied)
            }}>
              <Copy aria-hidden />
              {text.copyValue}<span className="sr-only">: {record.type} {record.name}</span>
            </Button>
          </li>
        ))}
      </ul>
    </section>
  )
}
