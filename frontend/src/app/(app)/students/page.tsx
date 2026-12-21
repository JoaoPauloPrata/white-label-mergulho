import Link from "next/link"
import { Suspense } from "react"
import { PageBody, PageHeader } from "@/components/page-header"
import type { Audience, ClassGroupItem, Level, StaffOption, StudentPage } from "@/lib/academics"
import { schoolApi } from "@/lib/access"
import { cn } from "@/lib/utils"
import { getCurrentTenant, getText } from "@/lib/tenant"
import { academicMessages } from "@/messages/academics.pt-BR"
import { ClassesView } from "./classes-view"
import { StudentsView } from "./students-view"
import { WaitingView } from "./waiting-view"
import { LoadingState } from "@/components/ui/spinner"

type Tab = "students" | "classes" | "waiting"

export async function generateMetadata() {
  const tenant = await getCurrentTenant()
  return { title: tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.students : undefined }
}

/** Students and classes of the active school (tasks 041–045). */
export default function StudentsPage({ searchParams }: PageProps<"/students">) {
  return (
    <PageBody>
      <Suspense fallback={<LoadingState className="min-h-40" />}>
        <Content searchParams={searchParams} />
      </Suspense>
    </PageBody>
  )
}

async function Content({ searchParams }: { searchParams: PageProps<"/students">["searchParams"] }) {
  const params = await searchParams
  const value = (key: string) => (typeof params[key] === "string" ? (params[key] as string) : undefined)
  const tab = (["classes", "waiting"].includes(value("tab") ?? "") ? value("tab") : "students") as Tab

  const { school, api } = await schoolApi("viewStudents")
  const canManageStudents = school.permissions.includes("manageStudents")
  const canManageClasses = school.permissions.includes("manageClasses")
  const [t, tenant, classes, levels] = await Promise.all([
    getText(),
    getCurrentTenant(),
    api.get<ClassGroupItem[]>(`/api/classes?includeInactive=${tab === "classes" && value("inactive") === "1"}`),
    api.get<Level[]>("/api/levels"),
  ])
  if (!classes.ok || !levels.ok) throw new Error("Could not load classes and levels.")
  const title = tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.students : ""

  const tabs: { key: Tab; label: string }[] = [
    { key: "students", label: t(academicMessages.students.tab) },
    { key: "classes", label: t(academicMessages.classes.tab) },
    ...(canManageStudents ? [{ key: "waiting" as Tab, label: academicMessages.students.waitingTab }] : []),
  ]

  let body: React.ReactNode
  if (tab === "classes") {
    const [staff, audiences] = await Promise.all([
      canManageClasses ? api.get<StaffOption[]>("/api/classes/staff") : Promise.resolve(null),
      api.get<Audience[]>("/api/audiences"),
    ])
    body = (
      <ClassesView classes={classes.data} levels={levels.data} staff={staff?.ok ? staff.data : []}
        audiences={audiences.ok ? audiences.data : []} canManage={canManageClasses} showInactive={value("inactive") === "1"} />
    )
  } else {
    const waiting = classes.data.find((c) => c.holding === "pendingDistribution")
    const query = new URLSearchParams({
      page: value("page") ?? "1",
      pageSize: "25",
      ...(tab === "waiting" && waiting ? { classGroupId: waiting.id, status: "active" } : {}),
      ...(tab === "students" && value("search") ? { search: value("search")! } : {}),
      ...(tab === "students" && value("classGroupId") ? { classGroupId: value("classGroupId")! } : {}),
      ...(tab === "students" && value("levelId") === "none" ? { withoutLevel: "true" } : {}),
      ...(tab === "students" && value("levelId") && value("levelId") !== "none" ? { levelId: value("levelId")! } : {}),
      ...(tab === "students" ? { status: value("status") ?? "active" } : {}),
    })
    const students = await api.get<StudentPage>(`/api/students?${query}`)
    if (!students.ok) throw new Error(`Could not load the students: ${students.error.code}`)
    body = tab === "waiting"
      ? <WaitingView page={students.data} classes={classes.data} levels={levels.data} />
      : <StudentsView page={students.data} classes={classes.data} levels={levels.data} canManage={canManageStudents} />
  }

  return (
    <>
      <PageHeader title={title} />
      <nav aria-label={title} className="flex gap-1 overflow-x-auto border-b">
        {tabs.map((item) => (
          <Link key={item.key} href={`/students?tab=${item.key}`} aria-current={item.key === tab ? "page" : undefined}
            className={cn("inline-flex min-h-11 items-center border-b-2 px-4 text-sm font-medium whitespace-nowrap",
              item.key === tab ? "border-primary text-foreground" : "border-transparent text-muted-foreground hover:text-foreground")}>
            {item.label}
          </Link>
        ))}
      </nav>
      {body}
    </>
  )
}
