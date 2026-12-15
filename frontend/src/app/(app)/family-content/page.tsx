import { Suspense } from "react"
import { ContentPage } from "@/components/content/content-page"
import { PageBody } from "@/components/page-header"
import { getCurrentTenant } from "@/lib/tenant"

export async function generateMetadata() {
  const tenant = await getCurrentTenant()
  return { title: tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.familyContent : undefined }
}

/** Content for families (task 085): staff and licensed partners (086). */
export default function FamilyContentPage({ searchParams }: PageProps<"/family-content">) {
  return (
    <PageBody>
      <Suspense fallback={<div className="h-60" aria-busy="true" />}>
        <Content searchParams={searchParams} />
      </Suspense>
    </PageBody>
  )
}

async function Content({ searchParams }: { searchParams: PageProps<"/family-content">["searchParams"] }) {
  const params = await searchParams
  const tenant = await getCurrentTenant()
  return (
    <ContentPage title={tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.familyContent : ""} basePath="/family-content"
      tabs={[]} section="family" search={typeof params.search === "string" ? params.search : undefined}
      view="viewFamilyContent" manage="manageFamilyContent" />
  )
}
