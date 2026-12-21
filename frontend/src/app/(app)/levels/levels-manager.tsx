"use client"

import { ArrowDown, ArrowUp, Plus, Trash2 } from "lucide-react"
import { useState, type FormEvent } from "react"
import { useText } from "@/components/branding-provider"
import { FormField } from "@/components/form-field"
import { NativeSelect } from "@/components/native-select"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import type { Audience, Level } from "@/lib/academics"
import { createBrowserApiClient } from "@/lib/api/browser"
import { useAction } from "@/lib/use-action"
import { academicMessages } from "@/messages/academics.pt-BR"

const text = academicMessages

type CompetencyRow = { key: string; id: string | null; name: string; category: string }

export function LevelsManager({ levels, audiences }: { levels: Level[]; audiences: Audience[] }) {
  const t = useText()
  const { run } = useAction()
  const [editing, setEditing] = useState<Level | "new" | null>(null)
  const api = createBrowserApiClient()

  async function move(index: number, delta: number) {
    const ids = levels.map((l) => l.id)
    const [item] = ids.splice(index, 1)
    ids.splice(index + delta, 0, item)
    await run(() => api.put("/api/levels/order", { levelIds: ids }))
  }

  return (
    <div className="grid min-w-0 gap-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,20rem)]">
      <section className="flex min-w-0 flex-col gap-3" aria-labelledby="levels-heading">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <h2 id="levels-heading" className="font-heading text-lg font-semibold">{t("{Terms:level}")}</h2>
          <Button className="h-11" onClick={() => setEditing("new")}>
            <Plus aria-hidden />
            {t(text.levels.create)}
          </Button>
        </div>
        <ol className="flex flex-col gap-2">
          {levels.map((level, index) => (
            <li key={level.id}>
              <Card className={level.isActive ? undefined : "opacity-70"}>
                <CardContent className="flex min-w-0 flex-wrap items-center gap-3">
                  <span className="w-6 text-center text-sm text-muted-foreground tabular-nums">{index + 1}</span>
                  <div className="flex min-w-0 flex-1 flex-col">
                    <span className="truncate font-medium">{level.name}</span>
                    <span className="truncate text-sm text-muted-foreground">
                      {level.competencies.map((c) => c.name).join(" · ") || "—"}
                    </span>
                  </div>
                  {level.audienceId && (
                    <Badge variant="outline">{audiences.find((a) => a.id === level.audienceId)?.name}</Badge>
                  )}
                  {!level.isActive && <Badge variant="secondary">{t(text.common.inactive)}</Badge>}
                  <Button variant="ghost" size="icon" className="size-11" disabled={index === 0}
                    aria-label={t(text.levels.moveUp, { name: level.name })} onClick={() => move(index, -1)}>
                    <ArrowUp aria-hidden />
                  </Button>
                  <Button variant="ghost" size="icon" className="size-11" disabled={index === levels.length - 1}
                    aria-label={t(text.levels.moveDown, { name: level.name })} onClick={() => move(index, 1)}>
                    <ArrowDown aria-hidden />
                  </Button>
                  <Button variant="outline" className="h-11" onClick={() => setEditing(level)}>
                    {text.common.edit}<span className="sr-only">: {level.name}</span>
                  </Button>
                </CardContent>
              </Card>
            </li>
          ))}
          {levels.length === 0 && (
            <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{t(text.levels.empty)}</li>
          )}
        </ol>
      </section>

      <AudiencesCard audiences={audiences} />

      {editing && (
        <LevelDialog level={editing === "new" ? null : editing} audiences={audiences} onClose={() => setEditing(null)} />
      )}
    </div>
  )
}

function LevelDialog({ level, audiences, onClose }: { level: Level | null; audiences: Audience[]; onClose: () => void }) {
  const t = useText()
  const { run, pending, error, fieldErrors } = useAction()
  const [rows, setRows] = useState<CompetencyRow[]>(() =>
    (level?.competencies ?? []).map((c) => ({ key: c.id, id: c.id, name: c.name, category: c.category ?? "" })),
  )

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const body = {
      name: form.get("name"),
      audienceId: form.get("audienceId") || null,
      isActive: form.get("isActive") === "on",
      competencies: rows.filter((r) => r.name.trim()).map((r) => ({ id: r.id, name: r.name, category: r.category || null })),
    }
    const api = createBrowserApiClient()
    const done = await run(() => (level ? api.put(`/api/levels/${level.id}`, body) : api.post("/api/levels", body)), text.common.saved)
    if (done !== undefined) onClose()
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90svh] overflow-y-auto sm:max-w-xl">
        <DialogHeader>
          <DialogTitle>{t(level ? text.levels.edit : text.levels.create)}</DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          <FormField id="level-name" label={text.levels.name} error={fieldErrors.name}>
            {(p) => <Input {...p} name="name" required maxLength={80} defaultValue={level?.name} className="h-11 text-base" />}
          </FormField>
          <FormField id="level-audience" label={t(text.levels.audience)}>
            {(p) => (
              <NativeSelect {...p} name="audienceId" defaultValue={level?.audienceId ?? ""}>
                <option value="">{t(text.levels.anyAudience)}</option>
                {audiences.map((a) => <option key={a.id} value={a.id}>{a.name}</option>)}
              </NativeSelect>
            )}
          </FormField>
          <label className="flex min-h-11 items-center gap-3">
            <input type="checkbox" name="isActive" defaultChecked={level?.isActive ?? true} className="size-5" />
            {text.levels.active}
          </label>
          <fieldset className="flex flex-col gap-2">
            <legend className="mb-1 text-sm font-medium">{t(text.levels.competencies)}</legend>
            {rows.map((row, index) => (
              <div key={row.key} className="grid grid-cols-[1fr_auto] gap-2 sm:grid-cols-[2fr_1fr_auto]">
                <Input aria-label={`${t(text.levels.competencyName)} ${index + 1}`} value={row.name} maxLength={200}
                  onChange={(e) => setRows((all) => all.map((r) => (r.key === row.key ? { ...r, name: e.target.value } : r)))}
                  className="h-11 text-base" />
                <Input aria-label={`${text.levels.category} ${index + 1}`} placeholder={text.levels.category} value={row.category}
                  maxLength={80}
                  onChange={(e) => setRows((all) => all.map((r) => (r.key === row.key ? { ...r, category: e.target.value } : r)))}
                  className="col-span-1 h-11 text-base max-sm:order-3 max-sm:col-span-2" />
                <Button type="button" variant="ghost" size="icon" className="size-11"
                  aria-label={`${text.common.remove}: ${row.name || index + 1}`}
                  onClick={() => setRows((all) => all.filter((r) => r.key !== row.key))}>
                  <Trash2 aria-hidden />
                </Button>
              </div>
            ))}
            <Button type="button" variant="outline" className="h-11 self-start"
              onClick={() => setRows((all) => [...all, { key: crypto.randomUUID(), id: null, name: "", category: "" }])}>
              <Plus aria-hidden />
              {t(text.levels.addCompetency)}
            </Button>
          </fieldset>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <DialogFooter>
            <Button type="button" variant="outline" className="h-11" onClick={onClose}>{text.common.cancel}</Button>
            <Button type="submit" className="h-11" loading={pending}>{pending ? text.common.saving : text.common.save}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

function AudiencesCard({ audiences }: { audiences: Audience[] }) {
  const t = useText()
  const { run, pending } = useAction()
  const [name, setName] = useState("")
  const api = createBrowserApiClient()

  async function add(event: FormEvent) {
    event.preventDefault()
    if (!name.trim()) return
    if ((await run(() => api.post("/api/audiences", { name }), text.common.saved)) !== undefined) setName("")
  }

  return (
    <Card className="h-fit">
      <CardHeader>
        <CardTitle><h2>{t(text.levels.audiencesTitle)}</h2></CardTitle>
        <CardDescription>{t(text.levels.audiencesHelp)}</CardDescription>
      </CardHeader>
      <CardContent className="flex flex-col gap-3">
        <ul className="flex flex-col gap-1">
          {audiences.map((audience) => (
            <li key={audience.id} className="flex min-h-11 items-center justify-between gap-2">
              <span className="truncate">{audience.name}</span>
              <Button variant="ghost" size="icon" className="size-11" aria-label={`${text.common.remove}: ${audience.name}`}
                onClick={() => run(() => api.delete(`/api/audiences/${audience.id}`), text.common.saved)}>
                <Trash2 aria-hidden />
              </Button>
            </li>
          ))}
          {audiences.length === 0 && <li className="text-sm text-muted-foreground">{t(text.levels.audienceEmpty)}</li>}
        </ul>
        <form onSubmit={add} className="flex gap-2">
          <Input aria-label={t(text.levels.newAudience)} placeholder={t(text.levels.newAudience)} value={name} maxLength={60}
            onChange={(e) => setName(e.target.value)} className="h-11 text-base" />
          <Button type="submit" className="h-11" loading={pending} disabled={!name.trim()}>{text.common.add}</Button>
        </form>
      </CardContent>
    </Card>
  )
}
