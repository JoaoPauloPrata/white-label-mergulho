import Link from "next/link"
import { PageHeader } from "@/components/page-header"
import { schoolApi, type Permission } from "@/lib/access"
import { cn } from "@/lib/utils"
import { ContentModule, type ContentCategory, type ContentFolder } from "./content-module"

/** Server part of a content page: loads the section and renders tabs when there is more than one section. */
export async function ContentPage({ title, basePath, tabs, section, search, view, manage }: {
  title: string
  basePath: string
  tabs: { key: string; label: string }[]
  section: string
  search: string | undefined
  view: Permission
  manage: Permission
}) {
  const { school, api } = await schoolApi(view)
  const canManage = school.permissions.includes(manage)
  const query = search ? `?search=${encodeURIComponent(search)}` : ""
  const [folders, categories] = await Promise.all([
    api.get<ContentFolder[]>(`/api/content/${section}${query}`),
    api.get<ContentCategory[]>(`/api/content/${section}/categories`),
  ])
  if (!folders.ok || !categories.ok) throw new Error("Could not load the content.")

  return (
    <>
      <PageHeader title={title} />
      {tabs.length > 1 && (
        <nav aria-label={title} className="flex gap-1 overflow-x-auto border-b">
          {tabs.map((tab) => (
            <Link key={tab.key} href={`${basePath}?section=${tab.key}`} aria-current={tab.key === section ? "page" : undefined}
              className={cn("inline-flex min-h-11 items-center border-b-2 px-4 text-sm font-medium whitespace-nowrap",
                tab.key === section ? "border-primary" : "border-transparent text-muted-foreground hover:text-foreground")}>
              {tab.label}
            </Link>
          ))}
        </nav>
      )}
      <ContentModule key={section} section={section} folders={folders.data} categories={categories.data} canManage={canManage} />
    </>
  )
}
