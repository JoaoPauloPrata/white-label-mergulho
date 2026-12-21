"use client"

import { TriangleAlert } from "lucide-react"
import { useRouter } from "next/navigation"
import { useState, useTransition, type FormEvent } from "react"
import { useText } from "@/components/branding-provider"
import { NativeSelect } from "@/components/native-select"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import type { ClassGroupItem } from "@/lib/academics"
import { useActiveSchool } from "@/components/shell/school-context"
import { openAuthenticatedFile } from "@/lib/download"
import { cn } from "@/lib/utils"
import { toast } from "sonner"
import { scheduleMessages } from "@/messages/schedule.pt-BR"

export type Report = {
  from: string
  to: string
  classes: { classGroupId: string; className: string; lessons: number; rate: number | null }[]
  students: {
    studentId: string
    fullName: string
    className: string
    lessons: number
    present: number
    absent: number
    rate: number | null
    consecutiveAbsences: number
  }[]
}

const text = scheduleMessages.report
const ALERT_STREAK = 3

/** Traffic light by attendance rate; the label goes with the color so it never relies on color alone. */
function Light({ rate }: { rate: number | null }) {
  if (rate === null) return <span>—</span>
  const [label, tone] = rate >= 0.8 ? [text.good, "bg-primary"] : rate >= 0.6 ? [text.attention, "bg-muted-foreground"] : [text.low, "bg-destructive"]
  return (
    <span className="inline-flex items-center gap-2 tabular-nums">
      <span aria-hidden className={cn("size-2.5 rounded-full", tone)} />
      {Math.round(rate * 100)}% <span className="text-muted-foreground">({label})</span>
    </span>
  )
}

export function ReportView({ report, error, classes, from, to, classGroupId }: {
  report: Report | null
  error: string | null
  classes: ClassGroupItem[]
  from: string
  to: string
  classGroupId: string
}) {
  const t = useText()
  const router = useRouter()
  const school = useActiveSchool()

  const [navigating, startTransition] = useTransition()
  const [exporting, setExporting] = useState(false)

  async function exportPdf() {
    const params = new URLSearchParams({ from, to, ...(classGroupId ? { classGroupId } : {}) })
    setExporting(true)
    const opened = await openAuthenticatedFile(`/api/reports/attendance.pdf?${params}`, school?.id)
    setExporting(false)
    if (!opened) toast.error("Não foi possível gerar o PDF.")
  }

  function apply(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const params = new URLSearchParams({ from: String(form.get("from")), to: String(form.get("to")) })
    if (form.get("classGroupId")) params.set("classGroupId", String(form.get("classGroupId")))
    startTransition(() => router.push(`/schedule/report?${params}`))
  }

  return (
    <div className="flex min-w-0 flex-col gap-6">
      <form onSubmit={apply} className="flex flex-wrap items-end gap-3">
        <div className="flex flex-col gap-2">
          <label htmlFor="r-from" className="text-sm font-medium">{text.from}</label>
          <Input id="r-from" name="from" type="date" defaultValue={from} className="h-11 text-base" />
        </div>
        <div className="flex flex-col gap-2">
          <label htmlFor="r-to" className="text-sm font-medium">{text.to}</label>
          <Input id="r-to" name="to" type="date" defaultValue={to} className="h-11 text-base" />
        </div>
        <div className="flex w-full flex-col gap-2 sm:w-56">
          <label htmlFor="r-class" className="text-sm font-medium">{t(text.classGroup)}</label>
          <NativeSelect id="r-class" name="classGroupId" defaultValue={classGroupId}>
            <option value="">{t(text.all)}</option>
            {classes.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </NativeSelect>
        </div>
        <Button type="submit" className="h-11" loading={navigating}>{text.apply}</Button>
        <Button type="button" variant="outline" className="h-11" loading={exporting} onClick={exportPdf}>Exportar PDF</Button>
      </form>
      <p className="text-sm text-muted-foreground">{text.legend}</p>

      {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      {report && report.students.length === 0 && (
        <p className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{text.empty}</p>
      )}

      {report && report.classes.length > 0 && (
        <Card>
          <CardHeader><CardTitle><h2>{t(text.byClass)}</h2></CardTitle></CardHeader>
          <CardContent className="overflow-x-auto">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t(text.classGroup)}</TableHead>
                  <TableHead className="text-right">{t(text.lessons)}</TableHead>
                  <TableHead>{text.rate}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {report.classes.map((c) => (
                  <TableRow key={c.classGroupId}>
                    <TableCell>{c.className}</TableCell>
                    <TableCell className="text-right tabular-nums">{c.lessons}</TableCell>
                    <TableCell><Light rate={c.rate} /></TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </CardContent>
        </Card>
      )}

      {report && report.students.length > 0 && (
        <Card>
          <CardHeader><CardTitle><h2>{t(text.byStudent)}</h2></CardTitle></CardHeader>
          <CardContent className="overflow-x-auto">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t("{Term:student}")}</TableHead>
                  <TableHead>{t(text.classGroup)}</TableHead>
                  <TableHead className="text-right">{text.present}</TableHead>
                  <TableHead className="text-right">{text.absent}</TableHead>
                  <TableHead>{text.rate}</TableHead>
                  <TableHead>{text.streak}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {report.students.map((s) => (
                  <TableRow key={`${s.studentId}-${s.className}`}>
                    <TableCell className="font-medium">{s.fullName}</TableCell>
                    <TableCell>{s.className}</TableCell>
                    <TableCell className="text-right tabular-nums">{s.present}</TableCell>
                    <TableCell className="text-right tabular-nums">{s.absent}</TableCell>
                    <TableCell><Light rate={s.rate} /></TableCell>
                    <TableCell>
                      {s.consecutiveAbsences >= ALERT_STREAK ? (
                        <span className="inline-flex items-center gap-1 font-medium text-destructive">
                          <TriangleAlert aria-hidden className="size-4" />
                          {t(text.streakAlert, { count: String(s.consecutiveAbsences) })}
                        </span>
                      ) : (
                        <span className="tabular-nums">{s.consecutiveAbsences}</span>
                      )}
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </CardContent>
        </Card>
      )}
    </div>
  )
}
