"use client"

import { FileText, Pencil, Plus, Trash2, Video } from "lucide-react"
import { usePathname, useRouter, useSearchParams } from "next/navigation"
import { useState, useTransition, type FormEvent } from "react"
import { toast } from "sonner"
import { FormField } from "@/components/form-field"
import { NativeSelect } from "@/components/native-select"
import { useActiveSchool, useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import { Spinner } from "@/components/ui/spinner"
import { Textarea } from "@/components/ui/textarea"
import { createSupabaseBrowserClient } from "@/lib/supabase/client"
import { useAction } from "@/lib/use-action"

export type ContentItem = { id: string; title: string; kind: "video" | "pdf"; url: string | null; hasFile: boolean; allowDownload: boolean }
export type ContentFolder = {
  id: string
  categoryId: string | null
  categoryName: string | null
  title: string
  description: string | null
  ageRange: string | null
  refMonth: number | null
  refYear: number | null
  isPublished: boolean
  items: ContentItem[]
}
export type ContentCategory = { id: string; name: string }

const text = {
  search: "Buscar por título",
  newFolder: "Nova pasta",
  editFolder: "Editar pasta",
  title: "Título",
  description: "Descrição",
  category: "Categoria",
  noCategory: "Sem categoria",
  ageRange: "Faixa etária",
  refMonth: "Mês de referência",
  refYear: "Ano de referência",
  published: "Publicada (visível para a equipe)",
  draft: "Rascunho",
  addItem: "Adicionar material",
  itemTitle: "Título do material",
  kind: "Tipo",
  video: "Vídeo (link)",
  pdf: "PDF",
  url: "Link (https)",
  file: "Arquivo PDF (até 20 MB)",
  allowDownload: "Permitir download",
  open: "Abrir",
  save: "Salvar",
  cancel: "Cancelar",
  remove: "Remover",
  saved: "Salvo.",
  empty: "Nenhum conteúdo publicado.",
  categories: "Categorias",
  newCategory: "Nova categoria",
  add: "Adicionar",
  openFailed: "Não foi possível abrir o material.",
}

/** One section of the content module (tasks 080, 081, 085). Managers see drafts and edit; others only read published. */
export function ContentModule({ section, folders, categories, canManage }: {
  section: string
  folders: ContentFolder[]
  categories: ContentCategory[]
  canManage: boolean
}) {
  const router = useRouter()
  const pathname = usePathname()
  const params = useSearchParams()
  const [editing, setEditing] = useState<ContentFolder | "new" | null>(null)
  const [adding, setAdding] = useState<ContentFolder | null>(null)
  const api = useSchoolApi()
  const { run, pending, isPending } = useAction()
  const [opening, setOpening] = useState<string | null>(null)
  const [navigating, startTransition] = useTransition()

  function search(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const next = new URLSearchParams(params)
    const value = String(new FormData(event.currentTarget).get("search") ?? "").trim()
    if (value) next.set("search", value)
    else next.delete("search")
    startTransition(() => router.push(`${pathname}?${next}`))
  }

  async function openItem(item: ContentItem) {
    if (item.url) {
      window.open(item.url, "_blank", "noopener,noreferrer")
      return
    }
    setOpening(item.id)
    const result = await api.get<{ url: string }>(`/api/content/${section}/items/${item.id}/link`)
    setOpening(null)
    if (result.ok) window.open(result.data.url, "_blank", "noopener")
    else toast.error(text.openFailed)
  }

  return (
    <div className="grid min-w-0 gap-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,18rem)]">
      <div className="flex min-w-0 flex-col gap-4">
        <div className="flex flex-wrap items-end gap-3">
          <form onSubmit={search} role="search" className="flex min-w-0 flex-1 basis-56 flex-col gap-2">
            <label htmlFor="content-search" className="flex items-center gap-2 text-sm font-medium">
              {text.search}
              {navigating && <Spinner className="size-3.5 text-primary" />}
            </label>
            <Input id="content-search" name="search" type="search" defaultValue={params.get("search") ?? ""} className="h-11 text-base" />
          </form>
          {canManage && (
            <Button className="h-11" onClick={() => setEditing("new")}>
              <Plus aria-hidden />
              {text.newFolder}
            </Button>
          )}
        </div>
        <ul className="flex flex-col gap-3">
          {folders.map((folder) => (
            <li key={folder.id}>
              <Card>
                <CardHeader>
                  <CardTitle className="flex flex-wrap items-center gap-2">
                    <h3 className="min-w-0 flex-1">{folder.title}</h3>
                    {folder.categoryName && <Badge variant="outline">{folder.categoryName}</Badge>}
                    {!folder.isPublished && <Badge variant="secondary">{text.draft}</Badge>}
                  </CardTitle>
                  {(folder.description || folder.ageRange || folder.refMonth) && (
                    <CardDescription>
                      {[folder.description, folder.ageRange, folder.refMonth && `${String(folder.refMonth).padStart(2, "0")}/${folder.refYear ?? ""}`]
                        .filter(Boolean).join(" · ")}
                    </CardDescription>
                  )}
                </CardHeader>
                <CardContent className="flex flex-col gap-2">
                  <ul className="flex flex-col gap-1">
                    {folder.items.map((item) => (
                      <li key={item.id} className="flex min-h-11 items-center gap-2">
                        {opening === item.id ? <Spinner className="shrink-0 text-primary" />
                          : item.kind === "video" ? <Video aria-hidden className="size-4 shrink-0" /> : <FileText aria-hidden className="size-4 shrink-0" />}
                        <button className="min-w-0 flex-1 truncate text-left underline underline-offset-4" onClick={() => openItem(item)}>
                          {item.title}
                        </button>
                        {canManage && (
                          <Button variant="ghost" size="icon" className="size-11" aria-label={`${text.remove}: ${item.title}`}
                            loading={isPending(item.id)} disabled={pending}
                            onClick={() => run(() => api.delete(`/api/content/${section}/items/${item.id}`), text.saved, item.id)}>
                            <Trash2 aria-hidden />
                          </Button>
                        )}
                      </li>
                    ))}
                  </ul>
                  {canManage && (
                    <div className="flex flex-wrap gap-2">
                      <Button variant="outline" className="h-11" onClick={() => setAdding(folder)}>
                        <Plus aria-hidden />{text.addItem}<span className="sr-only">: {folder.title}</span>
                      </Button>
                      <Button variant="ghost" className="h-11" onClick={() => setEditing(folder)}>
                        <Pencil aria-hidden />{text.editFolder}<span className="sr-only">: {folder.title}</span>
                      </Button>
                      <Button variant="ghost" className="h-11" loading={isPending(folder.id)} disabled={pending}
                        onClick={() => run(() => api.delete(`/api/content/${section}/folders/${folder.id}`), text.saved, folder.id)}>
                        <Trash2 aria-hidden />{text.remove}<span className="sr-only">: {folder.title}</span>
                      </Button>
                    </div>
                  )}
                </CardContent>
              </Card>
            </li>
          ))}
          {folders.length === 0 && <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{text.empty}</li>}
        </ul>
      </div>

      {canManage && <Categories section={section} categories={categories} />}
      {editing && <FolderDialog section={section} folder={editing === "new" ? null : editing} categories={categories} onClose={() => setEditing(null)} />}
      {adding && <ItemDialog section={section} folder={adding} onClose={() => setAdding(null)} />}
    </div>
  )
}

function Categories({ section, categories }: { section: string; categories: ContentCategory[] }) {
  const api = useSchoolApi()
  const { run, pending, isPending } = useAction()
  const [name, setName] = useState("")
  return (
    <Card className="h-fit">
      <CardHeader><CardTitle><h2>{text.categories}</h2></CardTitle></CardHeader>
      <CardContent className="flex flex-col gap-2">
        <ul className="flex flex-col gap-1">
          {categories.map((c) => (
            <li key={c.id} className="flex min-h-11 items-center justify-between gap-2">
              <span className="truncate">{c.name}</span>
              <Button variant="ghost" size="icon" className="size-11" aria-label={`${text.remove}: ${c.name}`}
                loading={isPending(c.id)} disabled={pending}
                onClick={() => run(() => api.delete(`/api/content/${section}/categories/${c.id}`), text.saved, c.id)}>
                <Trash2 aria-hidden />
              </Button>
            </li>
          ))}
        </ul>
        <form className="flex gap-2" onSubmit={async (e) => {
          e.preventDefault()
          if (name.trim() && (await run(() => api.post(`/api/content/${section}/categories`, { name }), text.saved, "add")) !== undefined) setName("")
        }}>
          <Input aria-label={text.newCategory} placeholder={text.newCategory} value={name} maxLength={60}
            onChange={(e) => setName(e.target.value)} className="h-11 text-base" />
          <Button type="submit" className="h-11" loading={isPending("add")} disabled={pending || !name.trim()}>{text.add}</Button>
        </form>
      </CardContent>
    </Card>
  )
}

function FolderDialog({ section, folder, categories, onClose }: {
  section: string
  folder: ContentFolder | null
  categories: ContentCategory[]
  onClose: () => void
}) {
  const api = useSchoolApi()
  const { run, pending, error } = useAction()

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const num = (k: string) => (form.get(k) ? Number(form.get(k)) : null)
    const body = {
      title: form.get("title"), description: form.get("description") || null, categoryId: form.get("categoryId") || null,
      ageRange: form.get("ageRange") || null, refMonth: num("refMonth"), refYear: num("refYear"), isPublished: form.get("isPublished") === "on",
    }
    const done = await run(() => (folder ? api.put(`/api/content/${section}/folders/${folder.id}`, body) : api.post(`/api/content/${section}/folders`, body)), text.saved)
    if (done !== undefined) onClose()
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90svh] overflow-y-auto">
        <DialogHeader><DialogTitle>{folder ? text.editFolder : text.newFolder}</DialogTitle></DialogHeader>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          <FormField id="cf-title" label={text.title}>
            {(p) => <Input {...p} name="title" required maxLength={160} defaultValue={folder?.title} className="h-11 text-base" />}
          </FormField>
          <FormField id="cf-desc" label={text.description}>
            {(p) => <Textarea {...p} name="description" maxLength={2000} defaultValue={folder?.description ?? ""} className="text-base" />}
          </FormField>
          <FormField id="cf-cat" label={text.category}>
            {(p) => (
              <NativeSelect {...p} name="categoryId" defaultValue={folder?.categoryId ?? ""}>
                <option value="">{text.noCategory}</option>
                {categories.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
              </NativeSelect>
            )}
          </FormField>
          <div className="grid grid-cols-3 gap-3">
            <FormField id="cf-age" label={text.ageRange}>
              {(p) => <Input {...p} name="ageRange" maxLength={40} defaultValue={folder?.ageRange ?? ""} className="h-11 text-base" />}
            </FormField>
            <FormField id="cf-month" label={text.refMonth}>
              {(p) => <Input {...p} name="refMonth" type="number" min={1} max={12} defaultValue={folder?.refMonth ?? ""} className="h-11 text-base" />}
            </FormField>
            <FormField id="cf-year" label={text.refYear}>
              {(p) => <Input {...p} name="refYear" type="number" min={2000} max={2100} defaultValue={folder?.refYear ?? ""} className="h-11 text-base" />}
            </FormField>
          </div>
          <label className="flex min-h-11 items-center gap-3">
            <input type="checkbox" name="isPublished" defaultChecked={folder?.isPublished ?? false} className="size-5" />
            {text.published}
          </label>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <DialogFooter>
            <Button type="button" variant="outline" className="h-11" onClick={onClose}>{text.cancel}</Button>
            <Button type="submit" className="h-11" loading={pending}>{text.save}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

function ItemDialog({ section, folder, onClose }: { section: string; folder: ContentFolder; onClose: () => void }) {
  const router = useRouter()
  const school = useActiveSchool()
  const [kind, setKind] = useState<"video" | "pdf">("video")
  const [busy, setBusy] = useState(false)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const source = new FormData(event.currentTarget)
    const form = new FormData()
    form.append("title", String(source.get("title") ?? ""))
    form.append("kind", kind)
    form.append("allowDownload", source.get("allowDownload") === "on" ? "true" : "false")
    const file = source.get("file")
    if (kind === "pdf" && file instanceof File && file.size > 0) form.append("file", file)
    else form.append("url", String(source.get("url") ?? ""))

    setBusy(true)
    const token = (await createSupabaseBrowserClient().auth.getSession()).data.session?.access_token
    const response = await fetch(`/api/content/${section}/folders/${folder.id}/items`, {
      method: "POST", body: form,
      headers: { ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(school ? { "X-School-Id": school.id } : {}) },
    }).catch(() => null)
    setBusy(false)
    if (!response?.ok) {
      toast.error((await response?.json().catch(() => null))?.title ?? "Não foi possível adicionar.")
      return
    }
    toast.success(text.saved)
    onClose()
    router.refresh()
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent>
        <DialogHeader><DialogTitle>{text.addItem}</DialogTitle></DialogHeader>
        <form onSubmit={submit} className="flex flex-col gap-4">
          <FormField id="ci-title" label={text.itemTitle}>
            {(p) => <Input {...p} name="title" required maxLength={160} className="h-11 text-base" />}
          </FormField>
          <FormField id="ci-kind" label={text.kind}>
            {(p) => (
              <NativeSelect {...p} value={kind} onChange={(e) => setKind(e.target.value as "video" | "pdf")}>
                <option value="video">{text.video}</option>
                <option value="pdf">{text.pdf}</option>
              </NativeSelect>
            )}
          </FormField>
          {kind === "pdf" && (
            <FormField id="ci-file" label={text.file}>
              {(p) => <Input {...p} name="file" type="file" accept="application/pdf" className="h-11 text-base" />}
            </FormField>
          )}
          <FormField id="ci-url" label={text.url}>
            {(p) => <Input {...p} name="url" type="url" inputMode="url" placeholder="https://" className="h-11 text-base" />}
          </FormField>
          <label className="flex min-h-11 items-center gap-3">
            <input type="checkbox" name="allowDownload" defaultChecked className="size-5" />
            {text.allowDownload}
          </label>
          <DialogFooter>
            <Button type="button" variant="outline" className="h-11" onClick={onClose}>{text.cancel}</Button>
            <Button type="submit" className="h-11" loading={busy}>{text.save}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
