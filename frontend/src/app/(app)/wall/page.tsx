import { Suspense } from "react"
import { PageBody, PageHeader } from "@/components/page-header"
import { schoolApi } from "@/lib/access"
import { getCurrentTenant } from "@/lib/tenant"
import { WallView, type WallPost } from "./wall-view"
import { LoadingState } from "@/components/ui/spinner"

export async function generateMetadata() {
  const tenant = await getCurrentTenant()
  return { title: tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.wall : undefined }
}

/** Wall of the active school (task 091), month by month. */
export default function WallPage({ searchParams }: PageProps<"/wall">) {
  return (
    <PageBody>
      <Suspense fallback={<LoadingState className="min-h-60" />}>
        <Content searchParams={searchParams} />
      </Suspense>
    </PageBody>
  )
}

async function Content({ searchParams }: { searchParams: PageProps<"/wall">["searchParams"] }) {
  const params = await searchParams
  const month = typeof params.month === "string" && /^\d{4}-\d{2}$/.test(params.month)
    ? params.month
    : new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(new Date()).slice(0, 7)

  const { school, api } = await schoolApi("viewWall")
  const [tenant, posts] = await Promise.all([getCurrentTenant(), api.get<WallPost[]>(`/api/wall?month=${month}-01`)])
  if (!posts.ok) throw new Error(`Could not load the wall: ${posts.error.code}`)

  return (
    <>
      <PageHeader title={tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.wall : ""} />
      <WallView posts={posts.data} month={month} canPublish={school.permissions.includes("publishPosts")} />
    </>
  )
}
