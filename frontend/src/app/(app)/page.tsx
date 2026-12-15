import { Suspense } from "react"
import { PageBody, PageHeader } from "@/components/page-header"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { getActiveSchool, getMySchools } from "@/lib/access"
import { getCurrentTenant, getText } from "@/lib/tenant"
import { messages } from "@/messages/pt-BR"
import { ApiStatus, ApiStatusFallback } from "./api-status"

/** Start page. The role dashboards replace the body in tasks 100–104. */
export default function Home() {
  return (
    <PageBody>
      <Suspense fallback={<div className="h-16" />}>
        <Header />
      </Suspense>

      <Card className="w-full max-w-md">
        <CardHeader>
          <CardTitle>
            <h2>{messages.apiStatus.title}</h2>
          </CardTitle>
        </CardHeader>
        <CardContent aria-live="polite">
          <Suspense fallback={<ApiStatusFallback />}>
            <ApiStatus />
          </Suspense>
        </CardContent>
      </Card>
    </PageBody>
  )
}

async function Header() {
  const [t, school, mine, tenant] = await Promise.all([
    getText(),
    getActiveSchool(),
    getMySchools(),
    getCurrentTenant(),
  ])
  const label = tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.dashboard : ""

  return (
    <PageHeader
      title={label}
      description={
        school
          ? `${school.name} · ${t(messages.dashboard.welcome)}`
          : mine.isTenantAdmin || mine.isPlatformAdmin
            ? t(messages.dashboard.adminWithoutSchool)
            : undefined
      }
    />
  )
}
