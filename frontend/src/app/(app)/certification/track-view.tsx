"use client"

import { Award, CheckCircle2, FileText, Lock, Video } from "lucide-react"
import Link from "next/link"
import { useState } from "react"
import { toast } from "sonner"
import { useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { useAction } from "@/lib/use-action"

type Lesson = { title: string; kind: "video" | "pdf"; url: string }
type TrackModule = {
  id: string
  title: string
  description: string | null
  workloadMinutes: number
  passPercent: number
  status: "locked" | "available" | "completed"
  bestScore: number | null
  lessons: Lesson[]
  quiz: { prompt: string; options: string[] }[]
}
export type Track = {
  modules: TrackModule[]
  completed: number
  percent: number
  workloadDoneMinutes: number
  workloadTotalMinutes: number
  certificate: { code: string; issuedAt: string; workloadMinutes: number } | null
  profileComplete: boolean
}

const hours = (minutes: number) => `${(minutes / 60).toLocaleString("pt-BR", { maximumFractionDigits: 1 })} h`

export function TrackView({ track }: { track: Track }) {
  const api = useSchoolApi()
  const { run, pending } = useAction()
  const done = track.modules.length > 0 && track.completed === track.modules.length

  async function certificate() {
    const link = await run(() => api.post<{ url: string }>("/api/certification/certificate"), track.certificate ? undefined : "Certificado emitido.")
    if (link) window.open(link.url, "_blank", "noopener")
  }

  if (track.modules.length === 0)
    return <p className="rounded-md border border-dashed p-6 text-center text-muted-foreground">Nenhum módulo publicado ainda.</p>

  return (
    <div className="flex flex-col gap-4">
      <Card>
        <CardContent className="flex flex-col gap-3 pt-6">
          <div className="flex flex-wrap items-baseline justify-between gap-2">
            <p className="text-sm text-muted-foreground">
              {track.completed} de {track.modules.length} módulos · {hours(track.workloadDoneMinutes)} de {hours(track.workloadTotalMinutes)}
            </p>
            <p className="text-2xl font-semibold tabular-nums">{track.percent}%</p>
          </div>
          <div className="h-2 overflow-hidden rounded-full bg-muted" role="progressbar" aria-valuenow={track.percent} aria-valuemin={0}
            aria-valuemax={100} aria-label="Progresso na trilha">
            <div className="h-full rounded-full bg-primary transition-[width]" style={{ width: `${track.percent}%` }} />
          </div>
          {done && (
            <div className="flex flex-wrap items-center gap-3">
              <Award aria-hidden className="size-5" />
              {track.certificate ? (
                <span className="text-sm">Certificado {track.certificate.code}</span>
              ) : !track.profileComplete ? (
                <span className="text-sm">
                  Cadastre seu CPF em <Link href="/account" className="underline underline-offset-4">Minha conta</Link> para emitir o certificado.
                </span>
              ) : (
                <span className="text-sm">Trilha concluída.</span>
              )}
              <Button className="h-11" loading={pending} disabled={!track.certificate && !track.profileComplete} onClick={certificate}>
                {track.certificate ? "Baixar certificado" : "Emitir certificado"}
              </Button>
            </div>
          )}
        </CardContent>
      </Card>

      <ol className="flex flex-col gap-3">
        {track.modules.map((module, index) => (
          <li key={module.id}>
            <ModuleCard module={module} index={index} />
          </li>
        ))}
      </ol>
    </div>
  )
}

function ModuleCard({ module, index }: { module: TrackModule; index: number }) {
  const api = useSchoolApi()
  const { run, pending, error } = useAction()
  const [answers, setAnswers] = useState<(number | null)[]>(() => module.quiz.map(() => null))
  const [result, setResult] = useState<{ score: number; passed: boolean; passPercent: number } | null>(null)
  const [open, setOpen] = useState(module.status === "available")

  async function submit() {
    const r = await run(() => api.post<{ score: number; passed: boolean; passPercent: number }>(
      `/api/certification/modules/${module.id}/attempts`, { answers }))
    if (!r) return
    setResult(r)
    if (r.passed) toast.success(`Aprovado com ${r.score}%.`)
  }

  const locked = module.status === "locked"
  return (
    <Card className={locked ? "opacity-70" : undefined}>
      <CardHeader>
        <CardTitle className="flex flex-wrap items-center gap-2">
          {module.status === "completed" ? <CheckCircle2 aria-hidden className="size-5" /> : locked ? <Lock aria-hidden className="size-5" /> : null}
          <h2 className="min-w-0 flex-1">{index + 1}. {module.title}</h2>
          <Badge variant={module.status === "completed" ? "success" : "outline"}>
            {module.status === "completed" ? "Concluído" : locked ? "Bloqueado" : "Disponível"}
          </Badge>
        </CardTitle>
        <CardDescription>
          {[module.description, hours(module.workloadMinutes), `nota mínima ${module.passPercent}%`,
            module.bestScore != null ? `sua melhor nota ${module.bestScore}%` : null].filter(Boolean).join(" · ")}
        </CardDescription>
      </CardHeader>
      {!locked && (
        <CardContent className="flex flex-col gap-4">
          <Button variant="outline" className="h-11 self-start" aria-expanded={open} onClick={() => setOpen(!open)}>
            {open ? "Recolher" : "Abrir módulo"}
          </Button>
          {open && (
            <>
              <ul className="flex flex-col gap-1">
                {module.lessons.map((lesson, i) => (
                  <li key={i}>
                    <a href={lesson.url} target="_blank" rel="noopener noreferrer"
                      className="inline-flex min-h-11 items-center gap-2 underline underline-offset-4">
                      {lesson.kind === "video" ? <Video aria-hidden className="size-4" /> : <FileText aria-hidden className="size-4" />}
                      {lesson.title}
                    </a>
                  </li>
                ))}
              </ul>
              <form className="flex flex-col gap-4" onSubmit={(e) => { e.preventDefault(); void submit() }}>
                {module.quiz.map((question, q) => (
                  <fieldset key={q} className="flex flex-col gap-1">
                    <legend className="mb-1 font-medium">{q + 1}. {question.prompt}</legend>
                    {question.options.map((option, o) => (
                      <label key={o} className="flex min-h-11 items-center gap-3">
                        <input type="radio" name={`q-${module.id}-${q}`} className="size-5" checked={answers[q] === o}
                          onChange={() => setAnswers(answers.map((a, i) => (i === q ? o : a)))} />
                        {option}
                      </label>
                    ))}
                  </fieldset>
                ))}
                {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
                {result && (
                  <p role="status" className="text-sm">
                    {result.passed ? `Aprovado com ${result.score}%.` : `Nota ${result.score}%: precisa de ${result.passPercent}%. Revise as aulas e tente de novo.`}
                  </p>
                )}
                <Button type="submit" className="h-11 self-start" loading={pending} disabled={answers.some((a) => a === null)}>
                  Enviar respostas
                </Button>
              </form>
            </>
          )}
        </CardContent>
      )}
    </Card>
  )
}
