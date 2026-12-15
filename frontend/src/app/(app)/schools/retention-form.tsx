"use client"

import { useState, type FormEvent } from "react"
import { useText } from "@/components/branding-provider"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { createBrowserApiClient } from "@/lib/api/browser"
import { useAction } from "@/lib/use-action"

/** Retention of inactive students of the network (task 052). Off by default: nothing is deleted. */
export function RetentionForm({ days }: { days: number | null }) {
  const t = useText()
  const { run, pending, error } = useAction()
  const [enabled, setEnabled] = useState(days !== null)

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    await run(() => createBrowserApiClient().put("/api/student-retention", { days: enabled ? Number(form.get("days")) : null }), "Retenção salva.")
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle><h2>{t("{Terms:student} inativ{g:student|os|as}")}</h2></CardTitle>
        <CardDescription>
          {t("Excluir automaticamente {terms:student} inativ{g:student|os|as} depois de um prazo, com matrículas, frequência e {terms:evaluation}. A exclusão não pode ser desfeita.")}
        </CardDescription>
      </CardHeader>
      <CardContent>
        <form onSubmit={save} className="flex flex-col gap-4">
          <label className="flex min-h-11 items-center gap-3">
            <input type="checkbox" className="size-5" checked={enabled} onChange={(e) => setEnabled(e.target.checked)} />
            Excluir depois de um prazo
          </label>
          {enabled && (
            <div className="flex flex-col gap-2">
              <label htmlFor="retention-days" className="text-sm font-medium">Dias inativo antes da exclusão (30 a 3650)</label>
              <Input id="retention-days" name="days" type="number" min={30} max={3650} required defaultValue={days ?? 365}
                className="h-11 w-40 text-base" />
            </div>
          )}
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <Button type="submit" className="h-11 self-start" disabled={pending}>Salvar</Button>
        </form>
      </CardContent>
    </Card>
  )
}
