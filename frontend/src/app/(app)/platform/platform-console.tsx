"use client"

import { Copy, ExternalLink, Globe, Plus } from "lucide-react"
import { useMemo, useState, type FormEvent } from "react"
import { toast } from "sonner"
import { FormField } from "@/components/form-field"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import { createBrowserApiClient } from "@/lib/api/browser"
import { PLATFORM_OPERATOR_SLUG } from "@/lib/branding"
import { useAction } from "@/lib/use-action"
import { platformMessages as text } from "@/messages/platform.pt-BR"
import { DomainsDialog } from "./domains-dialog"

export type TenantItem = {
  id: string
  name: string
  slug: string
  status: "active" | "suspended"
  hosts: string[]
  primaryHost: string
  schools: number
  activeStudents: number
  createdAt: string
}

type Provisioned = { tenantId: string; host: string; invitationCode: string; expiresAt: string }

export function PlatformConsole({ tenants }: { tenants: TenantItem[] }) {
  const { run, pending, isPending } = useAction()
  const [search, setSearch] = useState("")
  const [creating, setCreating] = useState(false)
  const [created, setCreated] = useState<Provisioned | null>(null)
  const [managingDomains, setManagingDomains] = useState<TenantItem | null>(null)
  const api = createBrowserApiClient()

  const visible = useMemo(() => {
    const term = search.trim().toLocaleLowerCase("pt-BR")
    return term ? tenants.filter((x) => `${x.name} ${x.slug}`.toLocaleLowerCase("pt-BR").includes(term)) : tenants
  }, [tenants, search])

  return (
    <div className="flex min-w-0 flex-col gap-4">
      <div className="flex flex-wrap items-end gap-3">
        <div className="flex min-w-0 flex-1 basis-56 flex-col gap-2">
          <label htmlFor="tenant-search" className="text-sm font-medium">{text.search}</label>
          <Input id="tenant-search" type="search" value={search} onChange={(e) => setSearch(e.target.value)} className="h-11 text-base" />
        </div>
        <Button className="h-11" onClick={() => setCreating(true)}>
          <Plus aria-hidden />
          {text.create}
        </Button>
      </div>

      <ul className="flex flex-col gap-2">
        {visible.map((tenant) => (
          <li key={tenant.id}>
            <Card>
              <CardContent className="flex min-w-0 flex-wrap items-center gap-3">
                <div className="flex min-w-0 flex-1 flex-col">
                  <span className="truncate font-medium">{tenant.name}</span>
                  <span className="truncate text-sm text-muted-foreground">
                    {tenant.hosts.join(", ")} · {text.counts.replace("{schools}", String(tenant.schools)).replace("{students}", String(tenant.activeStudents))}
                  </span>
                </div>
                <Badge variant={tenant.status === "active" ? "success" : "destructive"}>
                  {tenant.status === "active" ? text.active : text.suspended}
                </Badge>
                <Button variant="outline" className="h-11" onClick={() => setManagingDomains(tenant)}>
                  <Globe aria-hidden />
                  {text.domains.open}<span className="sr-only">: {tenant.name}</span>
                </Button>
                {tenant.slug !== PLATFORM_OPERATOR_SLUG && (
                  <Button variant="outline" className="h-11" render={<a href={`https://${tenant.primaryHost}/branding`} target="_blank" rel="noreferrer" />}>
                    <ExternalLink aria-hidden />
                    {text.openBrand}<span className="sr-only">: {tenant.name}</span>
                  </Button>
                )}
                <Button variant="ghost" className="h-11" loading={isPending(tenant.id)} disabled={pending}
                  onClick={() => run(() => api.post(`/api/platform/tenants/${tenant.id}/${tenant.status === "active" ? "suspend" : "reactivate"}`),
                    tenant.status === "active" ? text.suspendedToast : text.reactivatedToast, tenant.id)}>
                  {tenant.status === "active" ? text.suspend : text.reactivate}<span className="sr-only">: {tenant.name}</span>
                </Button>
              </CardContent>
            </Card>
          </li>
        ))}
        {visible.length === 0 && <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{text.empty}</li>}
      </ul>

      {managingDomains && (
        <DomainsDialog tenantId={managingDomains.id} tenantName={managingDomains.name} onClose={() => setManagingDomains(null)} />
      )}

      {creating && <ProvisionDialog onClose={() => setCreating(false)} onCreated={(p) => { setCreating(false); setCreated(p) }} />}

      <Dialog open={!!created} onOpenChange={(open) => !open && setCreated(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{text.createdTitle}</DialogTitle>
            <DialogDescription>{text.createdHelp.replace("{host}", created?.host ?? "")}</DialogDescription>
          </DialogHeader>
          {created && (
            <div className="flex flex-col gap-3">
              <p className="rounded-md bg-muted p-4 text-center font-mono text-3xl tracking-[0.3em]">{created.invitationCode}</p>
              <Button variant="outline" className="h-11" onClick={async () => {
                await navigator.clipboard.writeText(created.invitationCode)
                toast.success(text.copied)
              }}>
                <Copy aria-hidden />
                {text.copy}
              </Button>
            </div>
          )}
        </DialogContent>
      </Dialog>
    </div>
  )
}

function ProvisionDialog({ onClose, onCreated }: { onClose: () => void; onCreated: (p: Provisioned) => void }) {
  const { run, pending, error, fieldErrors } = useAction()

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const created = await run(() => createBrowserApiClient().post<Provisioned>("/api/platform/tenants", {
      name: form.get("name"), slug: form.get("slug"), host: form.get("host"), schoolName: form.get("schoolName"),
      managerName: form.get("managerName"), managerEmail: form.get("managerEmail"),
    }))
    if (created) onCreated(created)
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90svh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle>{text.create}</DialogTitle>
          <DialogDescription>{text.createHelp}</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          <FormField id="p-name" label={text.name} error={fieldErrors.name}>
            {(p) => <Input {...p} name="name" required maxLength={200} className="h-11 text-base" />}
          </FormField>
          <FormField id="p-slug" label={text.slug} help={text.slugHelp}>
            {(p) => <Input {...p} name="slug" required pattern="[a-z0-9-]+" maxLength={63} className="h-11 font-mono text-base" />}
          </FormField>
          <FormField id="p-host" label={text.host} help={text.hostHelp}>
            {(p) => <Input {...p} name="host" required className="h-11 font-mono text-base" />}
          </FormField>
          <FormField id="p-school" label={text.schoolName}>
            {(p) => <Input {...p} name="schoolName" required maxLength={200} className="h-11 text-base" />}
          </FormField>
          <FormField id="p-manager" label={text.managerName}>
            {(p) => <Input {...p} name="managerName" required maxLength={200} className="h-11 text-base" />}
          </FormField>
          <FormField id="p-email" label={text.managerEmail}>
            {(p) => <Input {...p} name="managerEmail" type="email" required className="h-11 text-base" />}
          </FormField>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <DialogFooter>
            <Button type="button" variant="outline" className="h-11" onClick={onClose}>{text.cancel}</Button>
            <Button type="submit" className="h-11" loading={pending}>{pending ? text.creating : text.create}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
