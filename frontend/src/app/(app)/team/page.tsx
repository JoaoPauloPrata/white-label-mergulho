import { PageBody, PageHeader } from "@/components/page-header"
import { getMySchools, schoolApi } from "@/lib/access"
import { getCurrentTenant, getText } from "@/lib/tenant"
import { accessMessages } from "@/messages/access.pt-BR"
import { TeamManager, type Invitation, type TeamMember } from "./team-manager"

export async function generateMetadata() {
  const tenant = await getCurrentTenant()
  return { title: tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.team : undefined }
}

/** Team of the active school (task 090), with invitations (022) and password reset codes (023). */
export default async function TeamPage() {
  const { school, api } = await schoolApi("viewTeam")
  const canManage = school.permissions.includes("manageTeam")
  const [t, tenant, mine, members, invitations, audiences] = await Promise.all([
    getText(),
    getCurrentTenant(),
    getMySchools(),
    api.get<TeamMember[]>("/api/team/members"),
    canManage ? api.get<Invitation[]>("/api/invitations") : Promise.resolve(null),
    api.get<{ id: string; name: string }[]>("/api/audiences"),
  ])
  if (!members.ok) throw new Error(`Could not load the team: ${members.error.code}`)

  const manageable = mine.schools
    .filter((s) => s.permissions.includes("manageTeam"))
    .map((s) => ({ id: s.id, name: s.name }))
  const title = tenant.status === "ok" ? tenant.tenant.branding.moduleLabels.team : ""

  return (
    <PageBody>
      <PageHeader title={title} description={t(accessMessages.team.description)} />
      <TeamManager
        members={members.data}
        invitations={invitations?.ok ? invitations.data : []}
        canManage={canManage}
        canInviteLicensee={mine.isTenantAdmin || mine.isPlatformAdmin}
        manageableSchools={manageable}
        activeSchoolId={school.id}
        audiences={audiences.ok ? audiences.data : []}
      />
    </PageBody>
  )
}
