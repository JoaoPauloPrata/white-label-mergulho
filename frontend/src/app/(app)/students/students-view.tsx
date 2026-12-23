"use client"

import { FileSpreadsheet, HeartHandshake, Plus } from "lucide-react"
import Link from "next/link"
import { usePathname, useRouter, useSearchParams } from "next/navigation"
import { useEffect, useRef, useState, useTransition, type FormEvent } from "react"
import { useText } from "@/components/branding-provider"
import { LevelBadge } from "@/components/level-badge"
import { NativeSelect } from "@/components/native-select"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Spinner } from "@/components/ui/spinner"
import { ageFrom, type ClassGroupItem, type Level, type StudentPage } from "@/lib/academics"
import { cn } from "@/lib/utils"
import { academicMessages } from "@/messages/academics.pt-BR"
import { StudentDialog } from "./student-dialog"

const text = academicMessages.students
const common = academicMessages.common

/** Student list with search, filters and pagination in the URL (task 045). */
export function StudentsView({ page, classes, levels, canManage }: {
  page: StudentPage
  classes: ClassGroupItem[]
  levels: Level[]
  canManage: boolean
}) {
  const t = useText()
  const router = useRouter()
  const pathname = usePathname()
  const params = useSearchParams()
  const [creating, setCreating] = useState(false)
  const [navigating, startTransition] = useTransition()
  const pages = Math.max(1, Math.ceil(page.total / page.pageSize))

  function update(changes: Record<string, string | null>) {
    const next = new URLSearchParams(params)
    next.set("tab", "students")
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    if (!("page" in changes)) next.delete("page")
    startTransition(() => router.push(`${pathname}?${next}`))
  }

  // Search as the user types, 300 ms after the last key (DES-11); Enter searches at once.
  const [term, setTerm] = useState(params.get("search") ?? "")
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined)
  useEffect(() => () => clearTimeout(timer.current), [])

  function typed(value: string) {
    setTerm(value)
    clearTimeout(timer.current)
    timer.current = setTimeout(() => update({ search: value.trim() || null }), 300)
  }

  function search(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    clearTimeout(timer.current)
    update({ search: term.trim() || null })
  }

  return (
    <div className="flex min-w-0 flex-col gap-4">
      <div className="flex flex-wrap items-end gap-3">
        <form onSubmit={search} className="flex min-w-0 flex-1 basis-60 flex-col gap-2" role="search">
          <label htmlFor="student-search" className="flex items-center gap-2 text-sm font-medium">
            {common.search}
            {navigating && <Spinner className="size-3.5 text-primary" />}
          </label>
          <Input id="student-search" name="search" type="search" value={term} onChange={(e) => typed(e.target.value)} className="h-11 text-base" />
        </form>
        <div className="flex w-full flex-col gap-2 sm:w-48">
          <label htmlFor="filter-class" className="text-sm font-medium">{t(text.filterClass)}</label>
          <NativeSelect id="filter-class" value={params.get("classGroupId") ?? ""} onChange={(e) => update({ classGroupId: e.target.value || null })}>
            <option value="">{common.all}</option>
            {classes.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </NativeSelect>
        </div>
        <div className="flex w-full flex-col gap-2 sm:w-44">
          <label htmlFor="filter-level" className="text-sm font-medium">{t(text.filterLevel)}</label>
          <NativeSelect id="filter-level" value={params.get("levelId") ?? ""} onChange={(e) => update({ levelId: e.target.value || null })}>
            <option value="">{common.all}</option>
            <option value="none">{t(text.withoutLevel)}</option>
            {levels.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}
          </NativeSelect>
        </div>
        <div className="flex w-full flex-col gap-2 sm:w-36">
          <label htmlFor="filter-status" className="text-sm font-medium">{text.filterStatus}</label>
          <NativeSelect id="filter-status" value={params.get("status") ?? "active"} onChange={(e) => update({ status: e.target.value })}>
            <option value="active">{text.statusActive}</option>
            <option value="inactive">{text.statusInactive}</option>
          </NativeSelect>
        </div>
        {canManage && (
          <Button variant="outline" className="h-11" render={<Link href="/students/import" />}>
            <FileSpreadsheet aria-hidden />
            Importar planilha
          </Button>
        )}
        {canManage && (
          <Button className="h-11" onClick={() => setCreating(true)}>
            <Plus aria-hidden />
            {t(text.create)}
          </Button>
        )}
      </div>

      <ul className={cn("flex flex-col gap-2 transition-opacity", navigating && "opacity-60")} aria-live="polite" aria-busy={navigating}>
        {page.items.map((student) => (
          <li key={student.id}>
            <Card className="transition-colors hover:bg-muted/50">
              <CardContent className="flex min-w-0 flex-wrap items-center gap-3">
                <Link href={`/students/${student.id}`} className="flex min-h-11 min-w-0 flex-1 flex-col justify-center after:absolute after:inset-0 relative">
                  <span className="flex items-center gap-2 truncate font-medium">
                    {student.fullName}
                    {student.specialAttention && (
                      <HeartHandshake aria-label={text.specialAttention} className="size-4 shrink-0 text-primary" />
                    )}
                  </span>
                  <span className="truncate text-sm text-muted-foreground">
                    {[student.birthDate && t(text.age, { years: String(ageFrom(student.birthDate)) }),
                      student.classes.map((c) => c.name).join(", ")].filter(Boolean).join(" · ")}
                  </span>
                </Link>
                <LevelBadge name={student.levelName} />
                {(() => {
                  const days = Math.min(...student.classes.map((c) => c.renewalInDays ?? Infinity))
                  return Number.isFinite(days) ? (
                    <Badge variant="outline">{days === 0 ? "Rematrícula hoje" : `Rematrícula em ${days} ${days === 1 ? "dia" : "dias"}`}</Badge>
                  ) : null
                })()}
                {!student.isActive && <Badge variant="secondary">{text.statusInactive}</Badge>}
              </CardContent>
            </Card>
          </li>
        ))}
        {page.items.length === 0 && (
          <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{t(text.empty)}</li>
        )}
      </ul>

      {pages > 1 && (
        <nav className="flex items-center justify-between gap-3" aria-label="Paginação">
          <Button variant="outline" className="h-11" disabled={page.page <= 1} onClick={() => update({ page: String(page.page - 1) })}>
            {common.previous}
          </Button>
          <span className="text-sm text-muted-foreground tabular-nums">
            {t(common.pageOf, { page: String(page.page), pages: String(pages) })}
          </span>
          <Button variant="outline" className="h-11" disabled={page.page >= pages} onClick={() => update({ page: String(page.page + 1) })}>
            {common.next}
          </Button>
        </nav>
      )}

      {creating && <StudentDialog classes={classes} levels={levels} onClose={() => setCreating(false)} />}
    </div>
  )
}
