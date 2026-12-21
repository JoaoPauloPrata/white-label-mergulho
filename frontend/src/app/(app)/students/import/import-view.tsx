"use client"

import { Download, Upload } from "lucide-react"
import Link from "next/link"
import { useState, type FormEvent } from "react"
import { toast } from "sonner"
import { useText } from "@/components/branding-provider"
import { useActiveSchool } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { openAuthenticatedFile } from "@/lib/download"
import { createSupabaseBrowserClient } from "@/lib/supabase/client"
import { cn } from "@/lib/utils"

type Row = { line: number; name: string; action: string; reason: string | null }
type Result = { applied: boolean; total: number; counts: Record<string, number>; rows: Row[] }
type Mode = "import" | "removal"

const ACTIONS: Record<string, string> = {
  create: "Criar",
  unchanged: "Sem mudança",
  ignore: "Ignorar",
  remove: "Excluir",
  notFound: "Não encontrado",
}
const REASONS: Record<string, string> = {
  nameMissing: "Nome em branco",
  guardianMissing: "Responsável em branco",
  dateInvalid: "Data de nascimento inválida (use DD/MM/AAAA)",
  genderInvalid: "Sexo inválido (feminino, masculino ou outro)",
  phoneInvalid: "Telefone inválido",
  emailInvalid: "E-mail inválido",
  classNotFound: "Turma não encontrada",
  classFull: "Turma lotada",
  duplicateInFile: "Repetido na planilha",
  ambiguous: "Mais de um com esse nome: informe a data de nascimento",
  alreadyInactive: "Já está inativo",
  invalid: "Dados inválidos",
}

/** Spreadsheet import (049) and bulk removal (050): always a preview first, then apply. */
export function ImportView({ canRemove }: { canRemove: boolean }) {
  const t = useText()
  const school = useActiveSchool()
  const [mode, setMode] = useState<Mode>("import")
  const [file, setFile] = useState<File | null>(null)
  const [result, setResult] = useState<Result | null>(null)
  const [busy, setBusy] = useState<"preview" | "apply" | null>(null)
  const [downloading, setDownloading] = useState(false)

  async function send(apply: boolean) {
    if (!file) return
    setBusy(apply ? "apply" : "preview")
    const form = new FormData()
    form.append("file", file)
    const token = (await createSupabaseBrowserClient().auth.getSession()).data.session?.access_token
    const path = mode === "import" ? "/api/students/import" : "/api/students/bulk-removal"
    const response = await fetch(`${path}?apply=${apply}`, {
      method: "POST", body: form,
      headers: { ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(school ? { "X-School-Id": school.id } : {}) },
    }).catch(() => null)
    setBusy(null)
    if (!response?.ok) {
      toast.error((await response?.json().catch(() => null))?.title ?? "Não foi possível ler a planilha.")
      return
    }
    const data = (await response.json()) as Result
    setResult(data)
    if (apply) {
      toast.success(mode === "import" ? `${data.counts.create ?? 0} cadastrados.` : `${data.counts.remove ?? 0} enviados para inativos.`)
      setFile(null)
    }
  }

  function preview(event: FormEvent) {
    event.preventDefault()
    void send(false)
  }

  const pendingAction = mode === "import" ? result?.counts.create ?? 0 : result?.counts.remove ?? 0

  return (
    <div className="flex flex-col gap-4">
      {canRemove && (
        <nav aria-label="Tipo de operação" className="flex gap-1 border-b">
          {(["import", "removal"] as const).map((m) => (
            <button key={m} type="button" aria-current={mode === m ? "page" : undefined}
              onClick={() => { setMode(m); setResult(null); setFile(null) }}
              className={cn("min-h-11 border-b-2 px-4 text-sm font-medium",
                mode === m ? "border-primary" : "border-transparent text-muted-foreground hover:text-foreground")}>
              {m === "import" ? t("Importar {terms:student}") : t("Excluir em massa")}
            </button>
          ))}
        </nav>
      )}

      <Card>
        <CardHeader>
          <CardTitle><h2>{mode === "import" ? "Planilha de cadastro" : "Planilha de exclusão"}</h2></CardTitle>
          <CardDescription>
            {mode === "import"
              ? "Arquivo .xlsx ou .csv com as colunas do modelo. Nada é gravado antes da confirmação; reenviar a mesma planilha não duplica."
              : t("Colunas nome, nascimento e acao. Linhas com acao \"excluir\" vão para {terms:classGroup} de inativos, sem apagar o histórico.")}
          </CardDescription>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          {mode === "import" && (
            <Button variant="outline" className="h-11 self-start" loading={downloading}
              onClick={async () => {
                setDownloading(true)
                const opened = await openAuthenticatedFile("/api/students/import/template.xlsx", school?.id)
                setDownloading(false)
                if (!opened) toast.error("Não foi possível baixar o modelo.")
              }}>
              <Download aria-hidden />Baixar modelo
            </Button>
          )}
          <form onSubmit={preview} className="flex flex-wrap items-end gap-3">
            <div className="flex min-w-0 flex-1 basis-64 flex-col gap-2">
              <label htmlFor="import-file" className="text-sm font-medium">Planilha</label>
              <Input id="import-file" type="file" accept=".xlsx,.csv" className="h-11 text-base"
                onChange={(e) => { setFile(e.target.files?.[0] ?? null); setResult(null) }} />
            </div>
            <Button type="submit" className="h-11" loading={busy === "preview"} disabled={!file || busy !== null}><Upload aria-hidden />Ver prévia</Button>
          </form>
        </CardContent>
      </Card>

      {result && (
        <Card>
          <CardHeader>
            <CardTitle><h2>{result.applied ? "Resultado" : "Prévia"}</h2></CardTitle>
            <CardDescription>
              {Object.entries(result.counts).map(([action, count]) => `${ACTIONS[action] ?? action}: ${count}`).join(" · ") || "Nenhuma linha."}
            </CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-4">
            {!result.applied && pendingAction > 0 && (
              <Button className="h-11 self-start" loading={busy === "apply"} disabled={busy !== null || !file} onClick={() => send(true)}>
                {mode === "import" ? `Cadastrar ${pendingAction}` : `Enviar ${pendingAction} para inativos`}
              </Button>
            )}
            {result.applied && <Link href="/students" className="text-sm underline underline-offset-4">{t("Ver {terms:student}")}</Link>}
            <div className="max-h-[60svh] overflow-auto rounded-md border">
              <table className="w-full text-sm">
                <thead className="sticky top-0 bg-background text-left text-muted-foreground">
                  <tr><th className="px-3 py-2 font-medium">Linha</th><th className="px-3 py-2 font-medium">Nome</th><th className="px-3 py-2 font-medium">Ação</th><th className="px-3 py-2 font-medium">Motivo</th></tr>
                </thead>
                <tbody>
                  {result.rows.map((row) => (
                    <tr key={row.line} className="border-t">
                      <td className="px-3 py-2 tabular-nums">{row.line}</td>
                      <td className="px-3 py-2">{row.name || "—"}</td>
                      <td className="px-3 py-2">
                        <Badge variant={row.action === "ignore" || row.action === "notFound" ? "secondary" : "outline"}>{ACTIONS[row.action] ?? row.action}</Badge>
                      </td>
                      <td className="px-3 py-2 text-muted-foreground">{row.reason ? REASONS[row.reason] ?? row.reason : ""}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </CardContent>
        </Card>
      )}
    </div>
  )
}
