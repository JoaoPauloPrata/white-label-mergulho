"use client"

import { Trash2 } from "lucide-react"
import { useState, type FormEvent } from "react"
import { useText } from "@/components/branding-provider"
import { useSchoolApi } from "@/components/shell/school-context"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { Textarea } from "@/components/ui/textarea"
import { dateFormat } from "@/lib/academics"
import { useAction } from "@/lib/use-action"

export type StudentHistory = {
  attendance: { periodId: string | null; periodName: string | null; startDate: string | null; endDate: string | null; present: number; absent: number }[]
  levels: { fromLevel: string | null; toLevel: string | null; changedBy: string | null; changedAt: string; evaluationId: string | null }[]
}
export type StudentNote = { id: string; body: string; authorId: string; authorName: string | null; createdAt: string; canDelete: boolean }

const pct = (present: number, absent: number) => (present + absent ? Math.round((present / (present + absent)) * 100) : null)
const day = (iso: string) => dateFormat.format(new Date(`${iso}T12:00:00`))

/** Attendance per period, level timeline and internal notes of the profile (task 046). */
export function StudentRecords({ studentId, history, notes }: { studentId: string; history: StudentHistory; notes: StudentNote[] }) {
  const t = useText()
  const api = useSchoolApi()
  const { run, pending, error } = useAction()
  const [body, setBody] = useState("")

  async function add(event: FormEvent) {
    event.preventDefault()
    if ((await run(() => api.post(`/api/students/${studentId}/notes`, { body }), "Observação salva.")) !== undefined) setBody("")
  }

  return (
    <div className="grid min-w-0 gap-4 lg:grid-cols-2">
      <Card>
        <CardHeader><CardTitle><h2>Frequência por período</h2></CardTitle></CardHeader>
        <CardContent>
          {history.attendance.length === 0 ? (
            <p className="text-sm text-muted-foreground">{t("Nenhum{g:lesson||a} {term:lesson} registrad{g:lesson|o|a}.")}</p>
          ) : (
            <table className="w-full text-sm">
              <thead className="text-left text-muted-foreground">
                <tr><th className="py-2 font-medium">Período</th><th className="font-medium">Presenças</th><th className="font-medium">Faltas</th><th className="font-medium">%</th></tr>
              </thead>
              <tbody>
                {history.attendance.map((p) => (
                  <tr key={p.periodId ?? "none"} className="border-t">
                    <td className="py-2">
                      {p.periodName ?? "Fora de período"}
                      {p.startDate && p.endDate && <span className="block text-xs text-muted-foreground">{day(p.startDate)} a {day(p.endDate)}</span>}
                    </td>
                    <td className="tabular-nums">{p.present}</td>
                    <td className="tabular-nums">{p.absent}</td>
                    <td className="tabular-nums">{pct(p.present, p.absent) ?? "—"}%</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </CardContent>
      </Card>

      <Card>
        <CardHeader><CardTitle><h2>{t("Progressão de {term:level}")}</h2></CardTitle></CardHeader>
        <CardContent>
          {history.levels.length === 0 ? (
            <p className="text-sm text-muted-foreground">Nenhuma mudança registrada.</p>
          ) : (
            <ol className="flex flex-col gap-2 border-l pl-4 text-sm">
              {history.levels.map((l, i) => (
                <li key={i}>
                  <span className="font-medium">{l.fromLevel ?? "—"} → {l.toLevel ?? "—"}</span>
                  <span className="block text-xs text-muted-foreground">
                    {dateFormat.format(new Date(l.changedAt))}{l.changedBy ? ` · ${l.changedBy}` : ""}
                  </span>
                </li>
              ))}
            </ol>
          )}
        </CardContent>
      </Card>

      <Card className="lg:col-span-2">
        <CardHeader><CardTitle><h2>Observações internas</h2></CardTitle></CardHeader>
        <CardContent className="flex flex-col gap-3">
          <form onSubmit={add} className="flex flex-col gap-2">
            <label htmlFor="note-body" className="text-sm font-medium">Nova observação (só a equipe vê)</label>
            <Textarea id="note-body" value={body} maxLength={2000} onChange={(e) => setBody(e.target.value)} className="text-base" />
            {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
            <Button type="submit" className="h-11 self-start" loading={pending} disabled={!body.trim()}>Salvar observação</Button>
          </form>
          <ul className="flex flex-col divide-y">
            {notes.map((n) => (
              <li key={n.id} className="flex items-start gap-2 py-3">
                <div className="min-w-0 flex-1">
                  <p className="text-sm whitespace-pre-wrap">{n.body}</p>
                  <p className="text-xs text-muted-foreground">{n.authorName ?? "—"} · {dateFormat.format(new Date(n.createdAt))}</p>
                </div>
                {n.canDelete && (
                  <Button variant="ghost" size="icon" className="size-11" aria-label="Remover observação"
                    onClick={() => run(() => api.delete(`/api/students/${studentId}/notes/${n.id}`), "Observação removida.")}>
                    <Trash2 aria-hidden />
                  </Button>
                )}
              </li>
            ))}
          </ul>
        </CardContent>
      </Card>
    </div>
  )
}
