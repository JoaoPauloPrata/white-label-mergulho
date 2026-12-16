import { PageBody, PageHeader } from "@/components/page-header"
import { requireSchool } from "@/lib/access"
import { getText } from "@/lib/tenant"
import { ImportView } from "./import-view"

export const metadata = { title: "Importar planilha" }

/** Spreadsheet import (049) and bulk removal (050). */
export default async function ImportPage() {
  const [school, t] = await Promise.all([requireSchool("manageStudents"), getText()])
  const canRemove = school.role === "manager" || school.role === "tenantAdmin" || school.role === "platformAdmin"
  return (
    <PageBody>
      <PageHeader title={t("Importar {terms:student}")} />
      <ImportView canRemove={canRemove} />
    </PageBody>
  )
}
