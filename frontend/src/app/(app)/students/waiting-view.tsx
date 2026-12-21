"use client"

import { useState } from "react"
import { useText } from "@/components/branding-provider"
import { NativeSelect } from "@/components/native-select"
import { useSchoolApi } from "@/components/shell/school-context"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import type { ClassGroupItem, Level, StudentListItem, StudentPage } from "@/lib/academics"
import { useAction } from "@/lib/use-action"
import { academicMessages } from "@/messages/academics.pt-BR"

const text = academicMessages.students

/** Students waiting in the "awaiting distribution" class, each with an assisted move (task 044). */
export function WaitingView({ page, classes, levels }: { page: StudentPage; classes: ClassGroupItem[]; levels: Level[] }) {
  const t = useText()
  const waiting = classes.find((c) => c.holding === "pendingDistribution")
  const targets = classes.filter((c) => !c.holding && c.isActive)

  return (
    <div className="flex min-w-0 flex-col gap-4">
      <p className="text-base text-muted-foreground">{t(text.waitingHelp)}</p>
      <ul className="flex flex-col gap-2">
        {page.items.map((student) => (
          <li key={student.id}>
            <WaitingRow student={student} from={waiting!.id} targets={targets} levels={levels} />
          </li>
        ))}
        {page.items.length === 0 && (
          <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{t(text.empty)}</li>
        )}
      </ul>
    </div>
  )
}

function WaitingRow({ student, from, targets, levels }: {
  student: StudentListItem
  from: string
  targets: ClassGroupItem[]
  levels: Level[]
}) {
  const t = useText()
  const api = useSchoolApi()
  const { run, pending } = useAction()
  const [to, setTo] = useState(targets[0]?.id ?? "")
  const [level, setLevel] = useState("")
  const target = targets.find((c) => c.id === to)
  const needsLevel = !student.levelId && !target?.levelId

  return (
    <Card>
      <CardContent className="flex min-w-0 flex-wrap items-end gap-3">
        <span className="min-w-0 flex-1 basis-40 truncate font-medium">{student.fullName}</span>
        <div className="flex w-full flex-col gap-1 sm:w-52">
          <label htmlFor={`to-${student.id}`} className="text-sm">{t(text.moveTo)}</label>
          <NativeSelect id={`to-${student.id}`} value={to} onChange={(e) => setTo(e.target.value)}>
            {targets.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </NativeSelect>
        </div>
        {needsLevel && (
          <div className="flex w-full flex-col gap-1 sm:w-44">
            <label htmlFor={`lv-${student.id}`} className="text-sm">{t(text.level)}</label>
            <NativeSelect id={`lv-${student.id}`} value={level} onChange={(e) => setLevel(e.target.value)}>
              <option value="">—</option>
              {levels.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}
            </NativeSelect>
          </div>
        )}
        <Button className="h-11" loading={pending} disabled={!to || (needsLevel && !level)}
          onClick={() => run(() => api.post(`/api/students/${student.id}/move`,
            { fromClassGroupId: from, toClassGroupId: to, levelId: level || null }), text.done)}>
          {t(text.move)}<span className="sr-only">: {student.fullName}</span>
        </Button>
      </CardContent>
    </Card>
  )
}
