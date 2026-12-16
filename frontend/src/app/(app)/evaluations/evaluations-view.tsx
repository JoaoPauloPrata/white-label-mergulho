"use client"

import Link from "next/link"
import { useRouter } from "next/navigation"
import { useMemo, useState } from "react"
import { useText } from "@/components/branding-provider"
import { LevelBadge } from "@/components/level-badge"
import { NativeSelect } from "@/components/native-select"
import { useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import type { ClassGroupItem } from "@/lib/academics"
import { cn } from "@/lib/utils"
import { useAction } from "@/lib/use-action"
import { evaluationMessages } from "@/messages/evaluations.pt-BR"

export type EvaluationStatus = "notEvaluated" | "draft" | "submitted" | "approved" | "rejected" | "completed"

export type EvaluationItem = {
  studentId: string
  studentName: string
  levelName: string | null
  className: string | null
  evaluationId: string | null
  status: EvaluationStatus
  percent: number | null
  phase: number | null
  pendingPromotion: boolean
  evaluatorId: string | null
  evaluatorName: string | null
  updatedAt: string | null
}

const text = evaluationMessages
const QUEUES: EvaluationStatus[] = ["submitted", "approved", "draft", "rejected", "notEvaluated", "completed"]

export function EvaluationsView({ items, classes, canEvaluate, canApprove, canPromote }: {
  items: EvaluationItem[]
  classes: ClassGroupItem[]
  canEvaluate: boolean
  canApprove: boolean
  canPromote: boolean
}) {
  const t = useText()
  const api = useSchoolApi()
  const router = useRouter()
  const { run, pending } = useAction()
  const [status, setStatus] = useState<EvaluationStatus | "">("")
  const [className, setClassName] = useState("")
  const [search, setSearch] = useState("")

  const counts = useMemo(() => Object.fromEntries(QUEUES.map((q) => [q, items.filter((i) => i.status === q).length])), [items])
  const visible = items.filter((i) =>
    (!status || i.status === status) && (!className || i.className === className)
    && (!search.trim() || i.studentName.toLocaleLowerCase("pt-BR").includes(search.trim().toLocaleLowerCase("pt-BR"))))

  async function start(studentId: string) {
    const created = await run(() => api.post<{ id: string }>("/api/evaluations", { studentId }))
    if (created) router.push(`/evaluations/${created.id}`)
  }

  function action(item: EvaluationItem): { label: string; href?: string; onClick?: () => void } | null {
    if (item.status === "notEvaluated") return canEvaluate ? { label: text.actions.evaluate, onClick: () => start(item.studentId) } : null
    const href = `/evaluations/${item.evaluationId}`
    if (item.status === "draft") return { label: text.actions.continue, href }
    if (item.status === "rejected") return { label: text.actions.redo, href }
    if (item.status === "submitted" && canApprove) return { label: text.actions.approve, href }
    if (item.status === "approved" && canPromote) return { label: text.sheet.promote, href }
    return { label: text.actions.view, href }
  }

  return (
    <div className="flex min-w-0 flex-col gap-4">
      <div role="group" aria-label={text.filterStatus} className="flex flex-wrap gap-2">
        {QUEUES.map((q) => (
          <button key={q} aria-pressed={status === q} onClick={() => setStatus(status === q ? "" : q)}
            className={cn("inline-flex min-h-11 items-center gap-2 rounded-md border px-3 text-sm",
              status === q ? "border-primary bg-primary text-primary-foreground" : "hover:bg-muted")}>
            {t(text.queues[q])}
            <span className="tabular-nums font-semibold">{counts[q]}</span>
          </button>
        ))}
      </div>

      <div className="flex flex-wrap items-end gap-3">
        <div className="flex min-w-0 flex-1 basis-56 flex-col gap-2">
          <label htmlFor="ev-search" className="text-sm font-medium">{t(text.search)}</label>
          <Input id="ev-search" type="search" value={search} onChange={(e) => setSearch(e.target.value)} className="h-11 text-base" />
        </div>
        <div className="flex w-full flex-col gap-2 sm:w-52">
          <label htmlFor="ev-class" className="text-sm font-medium">{t(text.filterClass)}</label>
          <NativeSelect id="ev-class" value={className} onChange={(e) => setClassName(e.target.value)}>
            <option value="">{t(text.all)}</option>
            {classes.map((c) => <option key={c.id} value={c.name}>{c.name}</option>)}
          </NativeSelect>
        </div>
      </div>

      <ul className="flex flex-col gap-2" aria-live="polite">
        {visible.map((item) => {
          const next = action(item)
          return (
            <li key={item.studentId}>
              <Card>
                <CardContent className="flex min-w-0 flex-wrap items-center gap-3">
                  <div className="flex min-w-0 flex-1 flex-col">
                    <span className="truncate font-medium">{item.studentName}</span>
                    <span className="truncate text-sm text-muted-foreground">
                      {[item.className, item.evaluatorName].filter(Boolean).join(" · ")}
                    </span>
                  </div>
                  <LevelBadge name={item.levelName} />
                  <Badge variant={item.status === "submitted" || item.status === "approved" ? "default" : "secondary"}>
                    {t(text.statuses[item.status])}
                  </Badge>
                  {item.phase && <span className="text-sm tabular-nums">{t(text.phase, { phase: String(item.phase) })} · {item.percent}%</span>}
                  {next && (next.href ? (
                    <Button variant="outline" className="h-11" render={<Link href={next.href} />}>
                      {next.label}<span className="sr-only">: {item.studentName}</span>
                    </Button>
                  ) : (
                    <Button className="h-11" disabled={pending} onClick={next.onClick}>
                      {next.label}<span className="sr-only">: {item.studentName}</span>
                    </Button>
                  ))}
                </CardContent>
              </Card>
            </li>
          )
        })}
        {visible.length === 0 && (
          <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{t(text.empty)}</li>
        )}
      </ul>
    </div>
  )
}
