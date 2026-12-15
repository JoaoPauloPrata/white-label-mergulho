import { PageBody, PageHeader } from "@/components/page-header"
import type { EvaluationPeriod } from "@/lib/academics"
import { schoolApi } from "@/lib/access"
import { getText } from "@/lib/tenant"
import { academicMessages } from "@/messages/academics.pt-BR"
import { SettingsForms, type SchoolDetails, type SchoolSettings } from "./settings-forms"

export async function generateMetadata() {
  const t = await getText()
  return { title: t(academicMessages.settings.title) }
}

/** School data, rules and evaluation periods of the active school (tasks 030, 031). */
export default async function SettingsPage() {
  const { api } = await schoolApi("manageSchoolSettings")
  const [t, details, settings, periods] = await Promise.all([
    getText(),
    api.get<SchoolDetails>("/api/schools/current"),
    api.get<SchoolSettings>("/api/school/settings"),
    api.get<EvaluationPeriod[]>("/api/school/evaluation-periods"),
  ])
  if (!details.ok || !settings.ok || !periods.ok) throw new Error("Could not load the school settings.")

  return (
    <PageBody>
      <PageHeader title={t(academicMessages.settings.title)} />
      <SettingsForms details={details.data} settings={settings.data} periods={periods.data} />
    </PageBody>
  )
}
