"use client"

import { FileSpreadsheet, FileText } from "lucide-react"
import { useState, type FormEvent } from "react"
import { toast } from "sonner"
import { useText } from "@/components/branding-provider"
import { FormField } from "@/components/form-field"
import { NativeSelect } from "@/components/native-select"
import { useActiveSchool } from "@/components/shell/school-context"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { openAuthenticatedFile } from "@/lib/download"

type Kind = "attendance" | "progressions" | "active" | "inactive"
type Range = "month" | "quarter" | "year" | "custom"

const KINDS: { key: Kind; label: string; format: "PDF" | "Excel"; period: boolean }[] = [
  { key: "attendance", label: "Frequência", format: "PDF", period: true },
  { key: "progressions", label: "Progressões de {term:level}", format: "PDF", period: true },
  { key: "active", label: "{Terms:student} ativ{g:student|os|as}", format: "PDF", period: false },
  { key: "inactive", label: "{Terms:student} excluíd{g:student|os|as}", format: "Excel", period: true },
]

const iso = (d: Date) => new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(d)

function rangeDates(range: Range, from: string, to: string): { from: string; to: string } {
  const today = iso(new Date())
  const [y, m] = today.split("-").map(Number)
  switch (range) {
    case "month": return { from: `${today.slice(0, 7)}-01`, to: today }
    case "quarter": return { from: iso(new Date(Date.UTC(y, m - 4, 1, 12))), to: today }
    case "year": return { from: `${y}-01-01`, to: today }
    default: return { from, to }
  }
}

/** Exportable reports (task 051). The API applies the class scope of the user (teachers: own classes). */
export function ReportsView() {
  const t = useText()
  const school = useActiveSchool()
  const [kind, setKind] = useState<Kind>("attendance")
  const [range, setRange] = useState<Range>("month")
  const [busy, setBusy] = useState(false)
  const selected = KINDS.find((k) => k.key === kind)!

  async function download(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const dates = rangeDates(range, String(form.get("from") ?? ""), String(form.get("to") ?? ""))
    if (selected.period && (!dates.from || !dates.to || dates.to < dates.from)) {
      toast.error("Informe um período válido.")
      return
    }
    const query = `from=${dates.from}&to=${dates.to}`
    const path = {
      attendance: `/api/reports/attendance.pdf?${query}`,
      progressions: `/api/reports/level-progressions.pdf?${query}`,
      active: "/api/reports/active-students.pdf",
      inactive: `/api/reports/inactive-students.xlsx?${query}`,
    }[kind]
    setBusy(true)
    const ok = await openAuthenticatedFile(path, school?.id)
    setBusy(false)
    if (!ok) toast.error("Não foi possível gerar o relatório.")
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle><h2>Gerar relatório</h2></CardTitle>
        <CardDescription>PDF com a marca do cliente; a lista de excluídos sai em planilha Excel.</CardDescription>
      </CardHeader>
      <CardContent>
        <form onSubmit={download} className="flex flex-col gap-4">
          <fieldset className="grid gap-2 sm:grid-cols-2">
            <legend className="mb-2 text-sm font-medium">Tipo</legend>
            {KINDS.map((k) => (
              <label key={k.key} className="flex min-h-11 cursor-pointer items-center gap-3 rounded-md border px-3 has-[:checked]:border-primary">
                <input type="radio" name="kind" className="size-5" checked={kind === k.key} onChange={() => setKind(k.key)} />
                {k.format === "PDF" ? <FileText aria-hidden className="size-4" /> : <FileSpreadsheet aria-hidden className="size-4" />}
                <span className="flex-1">{t(k.label)}</span>
                <span className="text-xs text-muted-foreground">{k.format}</span>
              </label>
            ))}
          </fieldset>
          {selected.period && (
            <div className="grid gap-3 sm:grid-cols-3">
              <FormField id="report-range" label="Período">
                {(p) => (
                  <NativeSelect {...p} value={range} onChange={(e) => setRange(e.target.value as Range)}>
                    <option value="month">Mês atual</option>
                    <option value="quarter">Último trimestre</option>
                    <option value="year">Ano letivo</option>
                    <option value="custom">Personalizado</option>
                  </NativeSelect>
                )}
              </FormField>
              {range === "custom" && (
                <>
                  <FormField id="report-from" label="De">{(p) => <Input {...p} name="from" type="date" required className="h-11 text-base" />}</FormField>
                  <FormField id="report-to" label="Até">{(p) => <Input {...p} name="to" type="date" required className="h-11 text-base" />}</FormField>
                </>
              )}
            </div>
          )}
          <Button type="submit" className="h-11 self-start" disabled={busy}>{busy ? "Gerando…" : "Baixar relatório"}</Button>
        </form>
      </CardContent>
    </Card>
  )
}
