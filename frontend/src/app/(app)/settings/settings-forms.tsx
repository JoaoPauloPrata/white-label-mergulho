"use client"

import { Plug } from "lucide-react"
import Link from "next/link"
import { type FormEvent } from "react"
import { useText } from "@/components/branding-provider"
import { FormField } from "@/components/form-field"
import { useCan, useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button, buttonVariants } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { formatDate, type EvaluationPeriod } from "@/lib/academics"
import { useAction } from "@/lib/use-action"
import { academicMessages } from "@/messages/academics.pt-BR"
import { integrationMessages } from "@/messages/integrations.pt-BR"
import { notificationMessages, type NotificationType } from "@/messages/notifications.pt-BR"

export type SchoolDetails = { id: string; name: string; city: string | null; state: string | null; zipCode: string | null }
export type SchoolSettings = { teacherCanApproveEvaluations: boolean; notifications: Record<string, boolean>; renewalWarningDays: number }

const text = academicMessages.settings
const common = academicMessages.common

export function SettingsForms({ details, settings, periods }: {
  details: SchoolDetails
  settings: SchoolSettings
  periods: EvaluationPeriod[]
}) {
  const t = useText()
  const can = useCan()
  const api = useSchoolApi()
  const detailsAction = useAction()
  const rulesAction = useAction()
  const periodAction = useAction()

  async function saveDetails(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    await detailsAction.run(() => api.put("/api/school/details", {
      name: form.get("name"), city: form.get("city") || null, state: form.get("state") || null, zipCode: form.get("zipCode") || null,
    }), common.saved)
  }

  async function saveRules(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    await rulesAction.run(() => api.put("/api/school/settings", {
      teacherCanApproveEvaluations: form.get("teacherCanApprove") === "on",
      renewalWarningDays: Number(form.get("renewalWarningDays")),
      notifications: Object.fromEntries(
        (Object.keys(notificationMessages.types) as NotificationType[]).map((type) => [type, form.get(`n-${type}`) === "on"]),
      ),
    }), common.saved)
  }

  async function openPeriod(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const formElement = event.currentTarget
    const form = new FormData(formElement)
    const done = await periodAction.run(() => api.post("/api/school/evaluation-periods", {
      name: form.get("name"), startDate: form.get("startDate"), endDate: form.get("endDate"),
    }), text.periodOpened)
    if (done !== undefined) formElement.reset()
  }

  return (
    <div className="grid min-w-0 gap-6 lg:grid-cols-2">
      <Card>
        <CardHeader><CardTitle><h2>{t(text.details)}</h2></CardTitle></CardHeader>
        <CardContent>
          <form onSubmit={saveDetails} className="flex flex-col gap-4" noValidate>
            <FormField id="school-name" label={text.name} error={detailsAction.fieldErrors.name}>
              {(p) => <Input {...p} name="name" required maxLength={200} defaultValue={details.name} className="h-11 text-base" />}
            </FormField>
            <div className="grid grid-cols-[1fr_5rem] gap-3">
              <FormField id="school-city" label={text.city}>
                {(p) => <Input {...p} name="city" maxLength={120} defaultValue={details.city ?? ""} className="h-11 text-base" />}
              </FormField>
              <FormField id="school-state" label={text.state}>
                {(p) => <Input {...p} name="state" maxLength={2} defaultValue={details.state ?? ""} className="h-11 text-base uppercase" />}
              </FormField>
            </div>
            <FormField id="school-zip" label={text.zipCode}>
              {(p) => <Input {...p} name="zipCode" inputMode="numeric" maxLength={9} defaultValue={details.zipCode ?? ""} className="h-11 text-base" />}
            </FormField>
            {detailsAction.error && <p role="alert" className="text-sm text-destructive">{detailsAction.error}</p>}
            <Button type="submit" className="h-11 self-start px-6" disabled={detailsAction.pending}>
              {detailsAction.pending ? common.saving : common.save}
            </Button>
          </form>
        </CardContent>
      </Card>

      <Card>
        <CardHeader><CardTitle><h2>{text.rules}</h2></CardTitle></CardHeader>
        <CardContent>
          <form onSubmit={saveRules} className="flex flex-col gap-4">
            <label className="flex min-h-11 items-start gap-3">
              <input type="checkbox" name="teacherCanApprove" defaultChecked={settings.teacherCanApproveEvaluations} className="mt-1 size-5" />
              <span className="flex flex-col">
                <span>{t(text.teacherCanApprove)}</span>
                <span className="text-sm text-muted-foreground">{t(text.teacherCanApproveHelp)}</span>
              </span>
            </label>
            <div className="flex flex-col gap-2">
              <label htmlFor="renewal-days" className="text-sm font-medium">Avisar a rematrícula com quantos dias de antecedência</label>
              <Input id="renewal-days" name="renewalWarningDays" type="number" min={1} max={90} required
                defaultValue={settings.renewalWarningDays} className="h-11 w-32 text-base" />
            </div>
            <fieldset className="flex flex-col gap-1">
              <legend className="mb-1 text-sm font-medium">{t(notificationMessages.preferences)}</legend>
              <p className="mb-2 text-sm text-muted-foreground">{t(notificationMessages.preferencesHelp)}</p>
              {(Object.keys(notificationMessages.typeNames) as NotificationType[]).map((type) => (
                <label key={type} className="flex min-h-11 items-center gap-3">
                  <input type="checkbox" name={`n-${type}`} defaultChecked={settings.notifications[type] !== false} className="size-5" />
                  {t(notificationMessages.typeNames[type])}
                </label>
              ))}
            </fieldset>
            <Button type="submit" className="h-11 self-start px-6" disabled={rulesAction.pending}>
              {rulesAction.pending ? common.saving : common.save}
            </Button>
          </form>
        </CardContent>
      </Card>

      <Card className="lg:col-span-2">
        <CardHeader>
          <CardTitle><h2>{t(text.periods)}</h2></CardTitle>
          <CardDescription>{text.periodsHelp}</CardDescription>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          <form onSubmit={openPeriod} className="grid gap-3 sm:grid-cols-[2fr_1fr_1fr_auto] sm:items-end" noValidate>
            <FormField id="period-name" label={text.periodName} error={periodAction.fieldErrors.name}>
              {(p) => <Input {...p} name="name" required maxLength={80} className="h-11 text-base" />}
            </FormField>
            <FormField id="period-start" label={text.startDate}>
              {(p) => <Input {...p} name="startDate" type="date" required className="h-11 text-base" />}
            </FormField>
            <FormField id="period-end" label={text.endDate}>
              {(p) => <Input {...p} name="endDate" type="date" required className="h-11 text-base" />}
            </FormField>
            <Button type="submit" className="h-11" disabled={periodAction.pending}>{text.openPeriod}</Button>
          </form>
          {periodAction.error && <p role="alert" className="text-sm text-destructive">{periodAction.error}</p>}
          <ul className="flex flex-col gap-2">
            {periods.map((period) => (
              <li key={period.id} className="flex min-h-11 flex-wrap items-center gap-3 rounded-md border px-3 py-2">
                <span className="min-w-0 flex-1 truncate font-medium">{period.name}</span>
                <span className="text-sm text-muted-foreground tabular-nums">
                  {formatDate(period.startDate)} – {formatDate(period.endDate)}
                </span>
                <Badge variant={period.isActive ? "success" : "secondary"}>
                  {period.isActive ? text.periodOpen : text.periodClosed}
                </Badge>
                {period.isActive && (
                  <Button variant="outline" className="h-11"
                    onClick={() => periodAction.run(() => api.post(`/api/school/evaluation-periods/${period.id}/close`), text.periodClosedToast)}>
                    {text.closePeriod}<span className="sr-only">: {period.name}</span>
                  </Button>
                )}
              </li>
            ))}
            {periods.length === 0 && <li className="text-sm text-muted-foreground">{text.noPeriods}</li>}
          </ul>
        </CardContent>
      </Card>
      {can("manageIntegrations") && (
        <Card>
          <CardHeader>
            <CardTitle><h2>{integrationMessages.settingsCard}</h2></CardTitle>
            <CardDescription>{t(integrationMessages.settingsCardBody)}</CardDescription>
          </CardHeader>
          <CardContent>
            <Link href="/integrations" className={buttonVariants({ variant: "outline", className: "h-11" })}>
              <Plug aria-hidden />{integrationMessages.open}
            </Link>
          </CardContent>
        </Card>
      )}
    </div>
  )
}
