"use client"

import { ArrowDown, ArrowUp, Pencil, Plus, Trash2 } from "lucide-react"
import { useState } from "react"
import { FormField } from "@/components/form-field"
import { NativeSelect } from "@/components/native-select"
import { useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import { Textarea } from "@/components/ui/textarea"
import { useAction } from "@/lib/use-action"

type Lesson = { title: string; kind: "video" | "pdf"; url: string }
type Question = { prompt: string; options: string[]; answer: number }
export type ManagedModule = {
  id: string
  title: string
  description: string | null
  workloadMinutes: number
  passPercent: number
  lessons: Lesson[]
  quiz: Question[]
  isPublished: boolean
}

const EMPTY: Omit<ManagedModule, "id"> = {
  title: "", description: null, workloadMinutes: 60, passPercent: 70, isPublished: false,
  lessons: [{ title: "", kind: "video", url: "" }], quiz: [{ prompt: "", options: ["", ""], answer: 0 }],
}

/** Modules of the track for who manages content (task 082). The answers are edited here and only read by the API. */
export function ModuleEditor({ modules }: { modules: ManagedModule[] }) {
  const api = useSchoolApi()
  const { run } = useAction()
  const [editing, setEditing] = useState<ManagedModule | "new" | null>(null)

  function move(index: number, delta: number) {
    const order = modules.map((m) => m.id)
    const [item] = order.splice(index, 1)
    order.splice(index + delta, 0, item)
    void run(() => api.put("/api/certification/modules/order", { order }), "Ordem salva.")
  }

  return (
    <Card>
      <CardHeader className="flex flex-row flex-wrap items-center justify-between gap-2">
        <CardTitle><h2>Módulos da trilha</h2></CardTitle>
        <Button className="h-11" onClick={() => setEditing("new")}><Plus aria-hidden />Novo módulo</Button>
      </CardHeader>
      <CardContent>
        <ol className="flex flex-col divide-y">
          {modules.map((m, i) => (
            <li key={m.id} className="flex min-h-14 flex-wrap items-center gap-2 py-2">
              <span className="min-w-0 flex-1 truncate">{i + 1}. {m.title}</span>
              {!m.isPublished && <Badge variant="secondary">Rascunho</Badge>}
              <span className="text-sm text-muted-foreground">{m.quiz.length} perguntas</span>
              <Button variant="ghost" size="icon" className="size-11" aria-label={`Subir ${m.title}`} disabled={i === 0} onClick={() => move(i, -1)}>
                <ArrowUp aria-hidden />
              </Button>
              <Button variant="ghost" size="icon" className="size-11" aria-label={`Descer ${m.title}`} disabled={i === modules.length - 1}
                onClick={() => move(i, 1)}>
                <ArrowDown aria-hidden />
              </Button>
              <Button variant="ghost" size="icon" className="size-11" aria-label={`Editar ${m.title}`} onClick={() => setEditing(m)}>
                <Pencil aria-hidden />
              </Button>
              <Button variant="ghost" size="icon" className="size-11" aria-label={`Remover ${m.title}`}
                onClick={() => run(() => api.delete(`/api/certification/modules/${m.id}`), "Módulo removido.")}>
                <Trash2 aria-hidden />
              </Button>
            </li>
          ))}
          {modules.length === 0 && <li className="py-4 text-muted-foreground">Nenhum módulo cadastrado.</li>}
        </ol>
      </CardContent>
      {editing && <ModuleDialog module={editing === "new" ? null : editing} onClose={() => setEditing(null)} />}
    </Card>
  )
}

function ModuleDialog({ module, onClose }: { module: ManagedModule | null; onClose: () => void }) {
  const api = useSchoolApi()
  const { run, pending, error } = useAction()
  const [draft, setDraft] = useState<Omit<ManagedModule, "id">>(() => (module ? structuredClone(module) : structuredClone(EMPTY)))
  const set = (patch: Partial<typeof draft>) => setDraft({ ...draft, ...patch })
  const setLesson = (i: number, patch: Partial<Lesson>) => set({ lessons: draft.lessons.map((l, j) => (j === i ? { ...l, ...patch } : l)) })
  const setQuestion = (i: number, patch: Partial<Question>) => set({ quiz: draft.quiz.map((q, j) => (j === i ? { ...q, ...patch } : q)) })

  async function save() {
    const body = { ...draft, description: draft.description || null }
    const done = await run(() => (module ? api.put(`/api/certification/modules/${module.id}`, body) : api.post("/api/certification/modules", body)), "Módulo salvo.")
    if (done !== undefined) onClose()
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90svh] overflow-y-auto sm:max-w-2xl">
        <DialogHeader><DialogTitle>{module ? "Editar módulo" : "Novo módulo"}</DialogTitle></DialogHeader>
        <form className="flex flex-col gap-4" onSubmit={(e) => { e.preventDefault(); void save() }}>
          <FormField id="cm-title" label="Título">
            {(p) => <Input {...p} required maxLength={160} value={draft.title} onChange={(e) => set({ title: e.target.value })} className="h-11 text-base" />}
          </FormField>
          <FormField id="cm-desc" label="Descrição">
            {(p) => <Textarea {...p} maxLength={2000} value={draft.description ?? ""} onChange={(e) => set({ description: e.target.value })} className="text-base" />}
          </FormField>
          <div className="grid grid-cols-2 gap-3">
            <FormField id="cm-work" label="Carga horária (minutos)">
              {(p) => <Input {...p} type="number" min={0} value={draft.workloadMinutes} onChange={(e) => set({ workloadMinutes: Number(e.target.value) })} className="h-11 text-base" />}
            </FormField>
            <FormField id="cm-pass" label="Nota mínima (%)">
              {(p) => <Input {...p} type="number" min={1} max={100} value={draft.passPercent} onChange={(e) => set({ passPercent: Number(e.target.value) })} className="h-11 text-base" />}
            </FormField>
          </div>

          <fieldset className="flex flex-col gap-3">
            <legend className="mb-2 font-medium">Aulas</legend>
            {draft.lessons.map((lesson, i) => (
              <div key={i} className="grid gap-2 rounded-md border p-3 sm:grid-cols-[1fr_8rem]">
                <Input aria-label={`Título da aula ${i + 1}`} placeholder="Título" value={lesson.title} onChange={(e) => setLesson(i, { title: e.target.value })} className="h-11 text-base" />
                <NativeSelect aria-label={`Tipo da aula ${i + 1}`} value={lesson.kind} onChange={(e) => setLesson(i, { kind: e.target.value as Lesson["kind"] })}>
                  <option value="video">Vídeo</option>
                  <option value="pdf">PDF</option>
                </NativeSelect>
                <Input aria-label={`Link da aula ${i + 1}`} type="url" placeholder="https://" value={lesson.url} onChange={(e) => setLesson(i, { url: e.target.value })} className="h-11 text-base" />
                <Button type="button" variant="ghost" className="h-11" onClick={() => set({ lessons: draft.lessons.filter((_, j) => j !== i) })}>Remover aula</Button>
              </div>
            ))}
            <Button type="button" variant="outline" className="h-11 self-start" onClick={() => set({ lessons: [...draft.lessons, { title: "", kind: "video", url: "" }] })}>
              <Plus aria-hidden />Aula
            </Button>
          </fieldset>

          <fieldset className="flex flex-col gap-3">
            <legend className="mb-2 font-medium">Quiz (marque a opção certa)</legend>
            {draft.quiz.map((question, i) => (
              <div key={i} className="flex flex-col gap-2 rounded-md border p-3">
                <Input aria-label={`Pergunta ${i + 1}`} placeholder={`Pergunta ${i + 1}`} value={question.prompt} onChange={(e) => setQuestion(i, { prompt: e.target.value })} className="h-11 text-base" />
                {question.options.map((option, o) => (
                  <div key={o} className="flex items-center gap-2">
                    <input type="radio" name={`answer-${i}`} className="size-5 shrink-0" aria-label={`Opção ${o + 1} é a certa`} checked={question.answer === o}
                      onChange={() => setQuestion(i, { answer: o })} />
                    <Input aria-label={`Opção ${o + 1} da pergunta ${i + 1}`} value={option} className="h-11 text-base"
                      onChange={(e) => setQuestion(i, { options: question.options.map((x, k) => (k === o ? e.target.value : x)) })} />
                  </div>
                ))}
                <div className="flex flex-wrap gap-2">
                  {question.options.length < 6 && (
                    <Button type="button" variant="ghost" className="h-11" onClick={() => setQuestion(i, { options: [...question.options, ""] })}>Opção</Button>
                  )}
                  {question.options.length > 2 && (
                    <Button type="button" variant="ghost" className="h-11"
                      onClick={() => setQuestion(i, { options: question.options.slice(0, -1), answer: Math.min(question.answer, question.options.length - 2) })}>
                      Remover última opção
                    </Button>
                  )}
                  <Button type="button" variant="ghost" className="h-11" onClick={() => set({ quiz: draft.quiz.filter((_, j) => j !== i) })}>Remover pergunta</Button>
                </div>
              </div>
            ))}
            <Button type="button" variant="outline" className="h-11 self-start" onClick={() => set({ quiz: [...draft.quiz, { prompt: "", options: ["", ""], answer: 0 }] })}>
              <Plus aria-hidden />Pergunta
            </Button>
          </fieldset>

          <label className="flex min-h-11 items-center gap-3">
            <input type="checkbox" className="size-5" checked={draft.isPublished} onChange={(e) => set({ isPublished: e.target.checked })} />
            Publicado (a equipe recebe uma notificação)
          </label>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <DialogFooter>
            <Button type="button" variant="outline" className="h-11" onClick={onClose}>Cancelar</Button>
            <Button type="submit" className="h-11" disabled={pending}>Salvar</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
