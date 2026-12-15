import { PageBody, PageHeader } from "@/components/page-header"
import { requireSchool } from "@/lib/access"
import { messages } from "@/messages/pt-BR"
import { ReportsView } from "./reports-view"

export const metadata = { title: messages.shell.adminItems.reports }

/** Exportable reports (task 051). */
export default async function ReportsPage() {
  await requireSchool("viewStudents")
  return (
    <PageBody>
      <PageHeader title={messages.shell.adminItems.reports} description="Relatórios dentro das turmas que você acompanha." />
      <ReportsView />
    </PageBody>
  )
}
