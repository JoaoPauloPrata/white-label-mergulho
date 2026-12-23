import { Suspense } from "react"
import { ContentPage } from "@/components/content/content-page"
import { PageBody } from "@/components/page-header"
import { getCurrentTenant } from "@/lib/tenant"
import { LoadingState } from "@/components/ui/spinner"

const TABS = [
  { key: "library", label: "Materiais" },
  { key: "tools", label: "Ferramentas" },
  { key: "updates", label: "Atualizações" },
]

export async function generateMetadata() {
  const tenant = await getCurrentTenant()
  return { title: tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.library : undefined }
}

/** Library of the staff (tasks 080, 081): materials, tools and updates. */
export default function LibraryPage({ searchParams }: PageProps<"/library">) {
  return (
    <PageBody>
      <Suspense fallback={<LoadingState className="min-h-60" />}>
        <Content searchParams={searchParams} />
      </Suspense>
    </PageBody>
  )
}

async function Content({ searchParams }: { searchParams: PageProps<"/library">["searchParams"] }) {
  const params = await searchParams
  const requested = typeof params.section === "string" ? params.section : "library"
  const section = TABS.some((t) => t.key === requested) ? requested : "library"
  const tenant = await getCurrentTenant()
  return (
    <ContentPage title={tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.library : ""} basePath="/library" tabs={TABS}
      section={section} search={typeof params.search === "string" ? params.search : undefined}
      view="viewLibrary" manage="manageLibrary" />
  )
}
