"use client"

import { useEffect, useState, type FormEvent } from "react"
import { toast } from "sonner"
import { FormField } from "@/components/form-field"
import { NativeSelect } from "@/components/native-select"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { LoadingState } from "@/components/ui/spinner"
import { Textarea } from "@/components/ui/textarea"
import { createBrowserApiClient } from "@/lib/api/browser"
import { openAuthenticatedFile } from "@/lib/download"
import { useAction } from "@/lib/use-action"
import { messages } from "@/messages/pt-BR"

type Template = { title: string | null; header: string | null; footer: string | null; signatureName: string | null; signatureRole: string | null; showLogo: boolean }
type Loaded = { template: Template; default: Template; customized: boolean }

const KINDS = [
  ["evaluation", "Avaliação"],
  ["certificate", "Certificado"],
  ["attendanceReport", "Relatório de frequência"],
  ["report", "Outros relatórios"],
] as const

/** PDF templates of the client (task 019): text blocks over the product layout; logo, colors and vocabulary are automatic. */
export function DocumentTemplates() {
  const [kind, setKind] = useState<string>("evaluation")
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const [loadFailed, setLoadFailed] = useState(false)
  const [previewing, setPreviewing] = useState(false)
  const { run, pending, isPending, error } = useAction()

  useEffect(() => {
    let cancelled = false
    void createBrowserApiClient().get<Loaded>(`/api/document-templates/${kind}`).then((r) => {
      if (cancelled) return
      if (r.ok) setLoaded(r.data)
      else setLoadFailed(true)
    })
    return () => {
      cancelled = true
    }
  }, [kind])

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const value = (k: string) => String(form.get(k) ?? "").trim() || null
    await run(() => createBrowserApiClient().put(`/api/document-templates/${kind}`, {
      title: value("title"), header: value("header"), footer: value("footer"),
      signatureName: value("signatureName"), signatureRole: value("signatureRole"), showLogo: form.get("showLogo") === "on",
    }), "Modelo salvo.", "save")
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle><h2>Modelos de PDF</h2></CardTitle>
        <CardDescription>
          Textos dos documentos gerados. Logo, cores e vocabulário do cliente entram sozinhos. Campos vazios usam o padrão.
        </CardDescription>
      </CardHeader>
      <CardContent className="flex flex-col gap-4">
        <FormField id="doc-kind" label="Documento">
          {(p) => (
            <NativeSelect {...p} value={kind} onChange={(e) => { setLoaded(null); setLoadFailed(false); setKind(e.target.value) }}>
              {KINDS.map(([k, label]) => <option key={k} value={k}>{label}</option>)}
            </NativeSelect>
          )}
        </FormField>
        {!loaded && (loadFailed
          ? <p role="alert" className="text-sm text-destructive">{messages.errors.unexpected}</p>
          : <LoadingState />)}
        {loaded && (
          <form key={kind + String(loaded.customized)} onSubmit={save} className="flex flex-col gap-4">
            <FormField id="doc-title" label="Título">
              {(p) => <Input {...p} name="title" maxLength={120} defaultValue={loaded.customized ? loaded.template.title ?? "" : ""}
                placeholder={loaded.default.title ?? ""} className="h-11 text-base" />}
            </FormField>
            <FormField id="doc-header" label="Texto do cabeçalho">
              {(p) => <Textarea {...p} name="header" maxLength={500} defaultValue={loaded.template.header ?? ""} className="text-base" />}
            </FormField>
            <FormField id="doc-footer" label="Rodapé">
              {(p) => <Input {...p} name="footer" maxLength={500} defaultValue={loaded.template.footer ?? ""} className="h-11 text-base" />}
            </FormField>
            <div className="grid gap-3 sm:grid-cols-2">
              <FormField id="doc-sign" label="Assinatura (nome)">
                {(p) => <Input {...p} name="signatureName" maxLength={120} defaultValue={loaded.template.signatureName ?? ""} className="h-11 text-base" />}
              </FormField>
              <FormField id="doc-role" label="Assinatura (cargo)">
                {(p) => <Input {...p} name="signatureRole" maxLength={120} defaultValue={loaded.template.signatureRole ?? ""} className="h-11 text-base" />}
              </FormField>
            </div>
            <label className="flex min-h-11 items-center gap-3">
              <input type="checkbox" name="showLogo" defaultChecked={loaded.template.showLogo} className="size-5" />
              Mostrar o logo
            </label>
            {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
            <div className="flex flex-wrap gap-2">
              <Button type="submit" className="h-11" loading={isPending("save")} disabled={pending}>Salvar modelo</Button>
              <Button type="button" variant="outline" className="h-11" loading={previewing}
                onClick={async () => {
                  setPreviewing(true)
                  const opened = await openAuthenticatedFile(`/api/document-templates/${kind}/preview`)
                  setPreviewing(false)
                  if (!opened) toast.error("Não foi possível gerar a prévia.")
                }}>
                Ver prévia
              </Button>
              {loaded.customized && (
                <Button type="button" variant="ghost" className="h-11" loading={isPending("reset")} disabled={pending}
                  onClick={async () => {
                    if (await run(() => createBrowserApiClient().delete(`/api/document-templates/${kind}`), "Modelo padrão restaurado.", "reset") !== undefined)
                      setLoaded({ ...loaded, template: loaded.default, customized: false })
                  }}>
                  Voltar ao padrão
                </Button>
              )}
            </div>
          </form>
        )}
      </CardContent>
    </Card>
  )
}
