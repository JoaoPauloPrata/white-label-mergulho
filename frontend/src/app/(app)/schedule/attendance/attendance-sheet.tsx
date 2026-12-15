"use client"

import { ArrowLeft, HeartHandshake, ScanLine } from "lucide-react"
import Link from "next/link"
import { useState } from "react"
import { useText } from "@/components/branding-provider"
import { useSchoolApi } from "@/components/shell/school-context"
import { Button } from "@/components/ui/button"
import { dateFormat, formatDate, formatTime } from "@/lib/academics"
import { cn } from "@/lib/utils"
import { useAction } from "@/lib/use-action"
import { scheduleMessages } from "@/messages/schedule.pt-BR"

export type Sheet = {
  classGroupId: string
  className: string
  date: string
  start: string
  taken: boolean
  takenAt: string | null
  students: {
    studentId: string
    fullName: string
    levelName: string | null
    specialAttention: boolean
    status: "present" | "absent" | null
    source: "manual" | "turnstile" | null
  }[]
}

const text = scheduleMessages.attendance

export function AttendanceSheet({ sheet, canTake }: { sheet: Sheet; canTake: boolean }) {
  const t = useText()
  const api = useSchoolApi()
  const { run, pending } = useAction()
  const [absent, setAbsent] = useState(() => new Set(sheet.students.filter((s) => s.status === "absent").map((s) => s.studentId)))

  function toggle(id: string) {
    setAbsent((current) => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }

  async function save() {
    await run(() => api.put(`/api/classes/${sheet.classGroupId}/attendance`, {
      date: sheet.date, start: `${formatTime(sheet.start)}:00`, absentStudentIds: [...absent],
    }), text.saved)
  }

  const presentCount = sheet.students.length - absent.size

  return (
    <div className="flex min-w-0 flex-col gap-4 pb-24">
      <Link href={`/schedule?date=${sheet.date}`} className="inline-flex min-h-11 items-center gap-2 self-start text-sm underline underline-offset-4">
        <ArrowLeft aria-hidden className="size-4" />
        {text.back}
      </Link>
      <header className="flex flex-col gap-1">
        <h1 className="font-heading text-2xl font-semibold tracking-tight">{text.title}</h1>
        <p className="text-base text-muted-foreground">
          {t(text.subtitle, { name: sheet.className, date: formatDate(sheet.date), time: formatTime(sheet.start) })}
        </p>
        {sheet.taken && sheet.takenAt && (
          <p className="text-sm">{t(text.alreadyTaken, { date: dateFormat.format(new Date(sheet.takenAt)) })}</p>
        )}
        <p className="text-sm text-muted-foreground">{canTake ? t(text.help) : text.readOnly}</p>
      </header>

      <ul className="flex flex-col gap-2">
        {sheet.students.map((student) => {
          const isAbsent = absent.has(student.studentId)
          return (
            <li key={student.studentId}>
              <button type="button" disabled={!canTake} aria-pressed={!isAbsent} onClick={() => toggle(student.studentId)}
                className={cn("flex min-h-14 w-full items-center gap-3 rounded-md border px-3 py-2 text-left transition-colors",
                  "focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none disabled:cursor-default",
                  isAbsent ? "border-destructive/50 bg-destructive/5" : "bg-background")}>
                <span className="flex min-w-0 flex-1 items-center gap-2">
                  {student.specialAttention && <HeartHandshake aria-label="Atenção especial" className="size-4 shrink-0 text-primary" />}
                  <span className="truncate font-medium">{student.fullName}</span>
                  {student.source === "turnstile" && !isAbsent && (
                    <ScanLine aria-label={text.turnstileHelp} className="size-4 shrink-0 text-muted-foreground" />
                  )}
                </span>
                <span className={cn("shrink-0 rounded px-2 py-1 text-sm font-medium",
                  isAbsent ? "bg-destructive text-white" : "bg-primary text-primary-foreground")}>
                  {isAbsent ? text.absent : text.present}
                </span>
              </button>
            </li>
          )
        })}
        {sheet.students.length === 0 && (
          <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{t(text.empty)}</li>
        )}
      </ul>

      {canTake && sheet.students.length > 0 && (
        <div className="fixed inset-x-0 bottom-0 z-20 border-t bg-background/95 px-4 py-3 backdrop-blur md:static md:border-0 md:bg-transparent md:p-0">
          <div className="mx-auto flex max-w-6xl items-center justify-between gap-3">
            <span className="text-sm tabular-nums" aria-live="polite">
              {t(text.summary, { present: String(presentCount), absent: String(absent.size) })}
            </span>
            <Button className="h-11 px-6" disabled={pending} onClick={save}>{pending ? text.saving : text.save}</Button>
          </div>
        </div>
      )}
    </div>
  )
}
