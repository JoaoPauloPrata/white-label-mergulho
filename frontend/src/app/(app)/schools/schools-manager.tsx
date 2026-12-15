"use client"

import { Plus } from "lucide-react"
import { useRouter } from "next/navigation"
import { useMemo, useState, type FormEvent } from "react"
import { toast } from "sonner"
import { useText } from "@/components/branding-provider"
import { FormField, fieldErrors } from "@/components/form-field"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import { createBrowserApiClient } from "@/lib/api/browser"
import { accessMessages } from "@/messages/access.pt-BR"

export type SchoolItem = {
  id: string
  name: string
  city: string | null
  state: string | null
  kind: "standard" | "licensed"
  status: "active" | "paused"
  managers: string[]
}

const text = accessMessages.schools

export function SchoolsManager({ schools }: { schools: SchoolItem[] }) {
  const t = useText()
  const router = useRouter()
  const [search, setSearch] = useState("")
  const [editing, setEditing] = useState<SchoolItem | "new" | null>(null)

  const visible = useMemo(() => {
    const term = search.trim().toLocaleLowerCase("pt-BR")
    return term
      ? schools.filter((s) => `${s.name} ${s.city ?? ""}`.toLocaleLowerCase("pt-BR").includes(term))
      : schools
  }, [schools, search])

  async function setStatus(school: SchoolItem, pause: boolean) {
    const result = await createBrowserApiClient().post(`/api/schools/${school.id}/${pause ? "pause" : "resume"}`)
    if (!result.ok) return toast.error(result.error.title)
    toast.success(t(pause ? text.paused : text.resumed))
    router.refresh()
  }

  return (
    <div className="flex min-w-0 flex-col gap-4">
      <div className="flex flex-wrap items-end gap-3">
        <div className="flex min-w-0 flex-1 basis-56 flex-col gap-2">
          <label htmlFor="school-search" className="text-sm font-medium">{text.search}</label>
          <Input id="school-search" type="search" value={search} onChange={(e) => setSearch(e.target.value)} className="h-11 text-base" />
        </div>
        <Button className="h-11" onClick={() => setEditing("new")}>
          <Plus aria-hidden />
          {t(text.create)}
        </Button>
      </div>

      <ul className="flex flex-col gap-2">
        {visible.map((school) => (
          <li key={school.id}>
            <Card>
              <CardContent className="flex min-w-0 flex-wrap items-center gap-3">
                <div className="flex min-w-0 flex-1 flex-col">
                  <span className="truncate font-medium">{school.name}</span>
                  <span className="truncate text-sm text-muted-foreground">
                    {[school.city && `${school.city}${school.state ? `/${school.state}` : ""}`,
                      school.managers.length ? school.managers.join(", ") : t(text.noManager)]
                      .filter(Boolean).join(" · ")}
                  </span>
                </div>
                {school.kind === "licensed" && <Badge variant="outline">Licenciada</Badge>}
                <Badge variant={school.status === "active" ? "secondary" : "destructive"}>
                  {t(school.status === "active" ? text.statusActive : text.statusPaused)}
                </Badge>
                <Button variant="outline" className="h-11" onClick={() => setEditing(school)}>
                  {t(text.edit)}<span className="sr-only">: {school.name}</span>
                </Button>
                <Button variant="ghost" className="h-11" onClick={() => setStatus(school, school.status === "active")}>
                  {school.status === "active" ? text.pause : text.resume}<span className="sr-only">: {school.name}</span>
                </Button>
              </CardContent>
            </Card>
          </li>
        ))}
        {visible.length === 0 && (
          <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{t(text.empty)}</li>
        )}
      </ul>

      {editing && <SchoolDialog school={editing === "new" ? null : editing} onClose={() => setEditing(null)} />}
    </div>
  )
}

function SchoolDialog({ school, onClose }: { school: SchoolItem | null; onClose: () => void }) {
  const t = useText()
  const router = useRouter()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [fields, setFields] = useState<Record<string, string>>({})

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const body = {
      name: form.get("name"),
      city: form.get("city") || null,
      state: form.get("state") || null,
      zipCode: form.get("zipCode") || null,
      licensed: form.get("licensed") === "on",
    }
    setBusy(true)
    setError(null)
    const api = createBrowserApiClient()
    const result = school ? await api.put(`/api/schools/${school.id}`, body) : await api.post("/api/schools", body)
    setBusy(false)
    if (!result.ok) {
      setFields(fieldErrors(result.error.fieldErrors))
      return setError(result.error.title)
    }
    toast.success(t(text.saved))
    onClose()
    router.refresh()
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t(school ? text.edit : text.create)}</DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          <FormField id="school-name" label={text.name} error={fields.name}>
            {(p) => <Input {...p} name="name" required maxLength={200} defaultValue={school?.name} className="h-11 text-base" />}
          </FormField>
          <div className="grid grid-cols-[1fr_5rem] gap-3">
            <FormField id="school-city" label={text.city}>
              {(p) => <Input {...p} name="city" maxLength={120} defaultValue={school?.city ?? ""} className="h-11 text-base" />}
            </FormField>
            <FormField id="school-state" label={text.state}>
              {(p) => <Input {...p} name="state" maxLength={2} defaultValue={school?.state ?? ""} className="h-11 text-base uppercase" />}
            </FormField>
          </div>
          <FormField id="school-zip" label={text.zipCode}>
            {(p) => <Input {...p} name="zipCode" inputMode="numeric" maxLength={9} placeholder="00000-000" className="h-11 text-base" />}
          </FormField>
          {!school && (
            <label className="flex min-h-11 items-center gap-3">
              <input type="checkbox" name="licensed" className="size-5" />
              {t(text.licensed)}
            </label>
          )}
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <DialogFooter>
            <Button type="button" variant="outline" className="h-11" onClick={onClose}>{accessMessages.common.cancel}</Button>
            <Button type="submit" className="h-11" disabled={busy}>{busy ? accessMessages.common.saving : accessMessages.common.save}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
