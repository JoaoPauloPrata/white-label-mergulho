"use client"

import { useRouter } from "next/navigation"
import { useTransition } from "react"
import { toast } from "sonner"
import { useText } from "@/components/branding-provider"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"
import { Spinner } from "@/components/ui/spinner"
import type { MySchool } from "@/lib/access"
import { messages } from "@/messages/pt-BR"
import { selectSchool } from "./actions"

/** Active-school selector: shown only to who has more than one school. Changing it reloads every page datum. */
export function SchoolSwitcher({
  schools,
  active,
}: {
  schools: MySchool[]
  active: MySchool | null
}) {
  const t = useText()
  const router = useRouter()
  const [pending, startTransition] = useTransition()

  if (!active) return null

  if (schools.length <= 1)
    return <p className="truncate text-sm font-medium">{active.name}</p>

  function change(id: string | null) {
    if (!id || id === active?.id) return
    startTransition(async () => {
      if (await selectSchool(id)) {
        router.refresh()
        const name = schools.find((s) => s.id === id)?.name ?? ""
        toast.success(t(messages.shell.schoolChanged, { name }))
      }
    })
  }

  return (
    <Select value={active.id} onValueChange={change} disabled={pending}>
      <SelectTrigger
        className="h-11 w-full max-w-72 min-w-0"
        aria-label={t(messages.shell.schoolSwitcher)}
      >
        <SelectValue>
          {(value: string) => schools.find((s) => s.id === value)?.name}
        </SelectValue>
        {pending && <Spinner className="ml-auto" />}
      </SelectTrigger>
      <SelectContent>
        {schools.map((school) => (
          <SelectItem key={school.id} value={school.id} className="min-h-11">
            {school.name}
          </SelectItem>
        ))}
      </SelectContent>
    </Select>
  )
}
