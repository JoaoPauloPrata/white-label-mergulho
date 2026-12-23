"use client"

import { Copy, MoreVertical, UserPlus } from "lucide-react"
import { useRouter } from "next/navigation"
import { useMemo, useState, type FormEvent } from "react"
import { toast } from "sonner"
import { useText } from "@/components/branding-provider"
import { FormField, fieldErrors } from "@/components/form-field"
import { useSchoolApi } from "@/components/shell/school-context"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu"
import { Input } from "@/components/ui/input"
import { accessMessages } from "@/messages/access.pt-BR"
import { messages } from "@/messages/pt-BR"

export type TeamMember = {
  userId: string
  fullName: string
  role: SchoolRole
  seesAllClasses: boolean
  isActive: boolean
  email: string | null
  phone: string | null
  audienceIds: string[]
}

export type Invitation = {
  id: string
  email: string
  fullName: string
  role: SchoolRole
  schoolIds: string[]
  schoolNames: string[]
  expiresAt: string
  expired: boolean
}

type SchoolRole = "manager" | "coordinator" | "teacher"
type Status = "all" | "active" | "inactive" | "pending"
type IssuedCode = { title: string; help: string; code: string; expiresAt: string }

const text = accessMessages.team
const ROLES: SchoolRole[] = ["manager", "coordinator", "teacher"]

const dateFormat = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" })

export function TeamManager({
  members,
  invitations,
  canManage,
  manageableSchools,
  activeSchoolId,
  audiences,
}: {
  members: TeamMember[]
  invitations: Invitation[]
  canManage: boolean
  manageableSchools: { id: string; name: string }[]
  activeSchoolId: string
  audiences: { id: string; name: string }[]
}) {
  const t = useText()
  const api = useSchoolApi()
  const router = useRouter()
  const [search, setSearch] = useState("")
  const [role, setRole] = useState<SchoolRole | "all">("all")
  const [status, setStatus] = useState<Status>("all")
  const [inviting, setInviting] = useState(false)
  const [editing, setEditing] = useState<TeamMember | null>(null)
  const [removing, setRemoving] = useState<TeamMember | null>(null)
  const [issued, setIssued] = useState<IssuedCode | null>(null)

  const roleLabel = (r: SchoolRole) => t(messages.shell.roles[r])

  const rows = useMemo(() => {
    const term = search.trim().toLocaleLowerCase("pt-BR")
    const matches = (name: string, r: SchoolRole) =>
      (!term || name.toLocaleLowerCase("pt-BR").includes(term)) && (role === "all" || role === r)
    return {
      members: members.filter(
        (m) => matches(m.fullName, m.role) && (status === "all" || (status === "active" ? m.isActive : status === "inactive" && !m.isActive)),
      ),
      invitations: invitations.filter((i) => matches(i.fullName, i.role) && (status === "all" || status === "pending")),
    }
  }, [members, invitations, search, role, status])

  const [running, setRunning] = useState(false)

  async function run(promise: Promise<{ ok: boolean; error?: { title: string } }>, success: string) {
    setRunning(true)
    const result = await promise
    setRunning(false)
    if (!result.ok) {
      toast.error(result.error?.title ?? messages.errors.unexpected)
      return false
    }
    toast.success(success)
    router.refresh()
    return true
  }

  async function issueResetCode(member: TeamMember) {
    const result = await api.post<{ code: string; expiresAt: string }>(`/api/team/members/${member.userId}/password-reset-code`)
    if (!result.ok) return toast.error(result.error.title)
    setIssued({ title: text.resetTitle, help: t(text.resetHelp, { name: member.fullName }), ...result.data })
  }

  async function reissueInvite(invitation: Invitation) {
    const result = await api.post<{ code: string; expiresAt: string }>(`/api/invitations/${invitation.id}/code`)
    if (!result.ok) return toast.error(result.error.title)
    setIssued({ title: text.codeTitle, help: t(text.codeHelp, { name: invitation.fullName }), ...result.data })
    router.refresh()
  }

  const activeCount = members.filter((m) => m.isActive).length
  const teacherCount = members.filter((m) => m.isActive && m.role === "teacher").length

  return (
    <div className="flex min-w-0 flex-col gap-6">
      <dl className="grid grid-cols-1 gap-3 sm:grid-cols-3">
        <Metric label={text.activeMembers} value={activeCount} />
        <Metric label={t(text.activeTeachers)} value={teacherCount} />
        {canManage && <Metric label={text.pendingInvites} value={invitations.length} />}
      </dl>

      <div className="flex flex-wrap items-end gap-3">
        <div className="flex min-w-0 flex-1 basis-56 flex-col gap-2">
          <label htmlFor="team-search" className="text-sm font-medium">{text.search}</label>
          <Input id="team-search" type="search" value={search} onChange={(e) => setSearch(e.target.value)} className="h-11 text-base" />
        </div>
        <NativeSelect id="team-role" label={text.filterRole} value={role} onChange={(v) => setRole(v as SchoolRole | "all")}
          options={[["all", text.all], ...ROLES.map((r) => [r, roleLabel(r)] as [string, string])]} />
        <NativeSelect id="team-status" label={text.filterStatus} value={status} onChange={(v) => setStatus(v as Status)}
          options={[["all", text.all], ["active", text.statusActive], ["inactive", text.statusInactive],
            ...(canManage ? [["pending", text.statusPending] as [string, string]] : [])]} />
        {canManage && (
          <Button className="h-11" onClick={() => setInviting(true)}>
            <UserPlus aria-hidden />
            {text.invite}
          </Button>
        )}
      </div>

      <ul className="flex flex-col gap-2" aria-live="polite">
        {rows.invitations.map((invitation) => (
          <li key={invitation.id}>
            <Card>
              <CardContent className="flex min-w-0 flex-wrap items-center gap-3">
                <div className="flex min-w-0 flex-1 flex-col">
                  <span className="truncate font-medium">{invitation.fullName}</span>
                  <span className="truncate text-sm text-muted-foreground">
                    {invitation.email} · {invitation.schoolNames.join(", ")}
                  </span>
                </div>
                <Badge variant="outline">{roleLabel(invitation.role)}</Badge>
                <Badge variant={invitation.expired ? "destructive" : "secondary"}>
                  {invitation.expired ? text.statusExpired : text.statusPending}
                </Badge>
                <RowMenu name={invitation.fullName} items={[
                  { label: text.newCode, onClick: () => reissueInvite(invitation) },
                  { label: text.cancelInvite, onClick: () => run(api.post(`/api/invitations/${invitation.id}/cancel`), text.inviteCancelled) },
                ]} />
              </CardContent>
            </Card>
          </li>
        ))}
        {rows.members.map((member) => (
          <li key={member.userId}>
            <Card className={member.isActive ? undefined : "opacity-70"}>
              <CardContent className="flex min-w-0 flex-wrap items-center gap-3">
                <div className="flex min-w-0 flex-1 flex-col">
                  <span className="truncate font-medium">{member.fullName || member.email}</span>
                  {member.email && <span className="truncate text-sm text-muted-foreground">{member.email}</span>}
                </div>
                <Badge variant="outline">{roleLabel(member.role)}</Badge>
                {!member.isActive && <Badge variant="secondary">{text.statusInactive}</Badge>}
                {canManage && member.isActive && (
                  <RowMenu name={member.fullName} items={[
                    { label: text.editRole, onClick: () => setEditing(member) },
                    { label: text.resetCode, onClick: () => issueResetCode(member) },
                    { label: t(text.deactivate), onClick: () => setRemoving(member), destructive: true },
                  ]} />
                )}
              </CardContent>
            </Card>
          </li>
        ))}
        {rows.members.length + rows.invitations.length === 0 && (
          <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{text.empty}</li>
        )}
      </ul>

      {inviting && (
        <InviteDialog
          roles={ROLES}
          roleLabel={roleLabel}
          schools={manageableSchools}
          defaultSchoolId={activeSchoolId}
          onClose={() => setInviting(false)}
          onCreated={(code, name) => {
            setInviting(false)
            setIssued({ title: text.codeTitle, help: t(text.codeHelp, { name }), ...code })
            router.refresh()
          }}
        />
      )}

      {editing && (
        <RoleDialog member={editing} roles={ROLES} roleLabel={roleLabel} audiences={audiences} saving={running} onClose={() => setEditing(null)}
          onSave={async (r, seesAll, audienceIds) => {
            setRunning(true)
            const saved = await api.put(`/api/team/members/${editing.userId}/audiences`, { audienceIds })
            if (!saved.ok) {
              await run(Promise.resolve(saved), text.roleSaved)
              return
            }
            if (await run(api.put(`/api/team/members/${editing.userId}/role`, { role: r, seesAllClasses: seesAll }), text.roleSaved))
              setEditing(null)
          }} />
      )}

      <Dialog open={!!removing} onOpenChange={(open) => !open && setRemoving(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t(text.deactivate)}</DialogTitle>
            <DialogDescription>{removing && t(text.deactivateConfirm, { name: removing.fullName })}</DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="outline" className="h-11" onClick={() => setRemoving(null)}>{accessMessages.common.cancel}</Button>
            <Button variant="destructive" className="h-11" loading={running} onClick={async () => {
              if (removing && await run(api.post(`/api/team/members/${removing.userId}/deactivate`), text.deactivated))
                setRemoving(null)
            }}>{t(text.deactivate)}</Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={!!issued} onOpenChange={(open) => !open && setIssued(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{issued?.title}</DialogTitle>
            <DialogDescription>{issued?.help}</DialogDescription>
          </DialogHeader>
          {issued && (
            <div className="flex flex-col gap-3">
              <p className="rounded-md bg-muted p-4 text-center font-mono text-3xl tracking-[0.3em]" aria-live="polite">
                {issued.code}
              </p>
              <p className="text-sm text-muted-foreground">
                {t(text.expiresAt, { date: dateFormat.format(new Date(issued.expiresAt)) })}
              </p>
              <Button variant="outline" className="h-11" onClick={async () => {
                await navigator.clipboard.writeText(issued.code)
                toast.success(accessMessages.common.copied)
              }}>
                <Copy aria-hidden />
                {accessMessages.common.copy}
              </Button>
            </div>
          )}
        </DialogContent>
      </Dialog>
    </div>
  )
}

function Metric({ label, value }: { label: string; value: number }) {
  return (
    <Card>
      <CardContent className="flex flex-col gap-1">
        <dt className="text-sm text-muted-foreground">{label}</dt>
        <dd className="font-heading text-2xl font-semibold tabular-nums">{value}</dd>
      </CardContent>
    </Card>
  )
}

function NativeSelect({ id, label, value, onChange, options }: {
  id: string
  label: string
  value: string
  onChange: (value: string) => void
  options: [string, string][]
}) {
  return (
    <div className="flex flex-col gap-2">
      <label htmlFor={id} className="text-sm font-medium">{label}</label>
      <select id={id} value={value} onChange={(e) => onChange(e.target.value)}
        className="h-11 rounded-md border border-input bg-background px-3 text-base focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none">
        {options.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
      </select>
    </div>
  )
}

function RowMenu({ name, items }: { name: string; items: { label: string; onClick: () => void; destructive?: boolean }[] }) {
  const t = useText()
  return (
    <DropdownMenu>
      <DropdownMenuTrigger render={<Button variant="ghost" size="icon" className="size-11" aria-label={t(text.actions, { name })} />}>
        <MoreVertical aria-hidden />
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end">
        {items.map((item) => (
          <DropdownMenuItem key={item.label} onClick={item.onClick} variant={item.destructive ? "destructive" : "default"} className="min-h-11">
            {item.label}
          </DropdownMenuItem>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  )
}

function InviteDialog({ roles, roleLabel, schools, defaultSchoolId, onClose, onCreated }: {
  roles: SchoolRole[]
  roleLabel: (r: SchoolRole) => string
  schools: { id: string; name: string }[]
  defaultSchoolId: string
  onClose: () => void
  onCreated: (code: { code: string; expiresAt: string }, name: string) => void
}) {
  const t = useText()
  const api = useSchoolApi()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [fields, setFields] = useState<Record<string, string>>({})

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    setBusy(true)
    setError(null)
    const fullName = String(form.get("fullName") ?? "")
    const result = await api.post<{ code: string; expiresAt: string }>("/api/invitations", {
      fullName,
      email: form.get("email"),
      role: form.get("role"),
      schoolIds: form.getAll("schoolIds"),
    })
    setBusy(false)
    if (!result.ok) {
      setFields(fieldErrors(result.error.fieldErrors))
      return setError(result.error.title)
    }
    onCreated(result.data, fullName)
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90svh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle>{text.inviteTitle}</DialogTitle>
          <DialogDescription>{text.inviteHelp}</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          <FormField id="invite-name" label={accessMessages.common.fullName} error={fields.fullName}>
            {(p) => <Input {...p} name="fullName" required autoComplete="off" className="h-11 text-base" />}
          </FormField>
          <FormField id="invite-email" label={accessMessages.common.email} error={fields.email}>
            {(p) => <Input {...p} name="email" type="email" inputMode="email" required autoComplete="off" className="h-11 text-base" />}
          </FormField>
          <FormField id="invite-role" label={text.role}>
            {(p) => (
              <select {...p} name="role" defaultValue="teacher"
                className="h-11 rounded-md border border-input bg-background px-3 text-base focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none">
                {roles.map((r) => <option key={r} value={r}>{roleLabel(r)}</option>)}
              </select>
            )}
          </FormField>
          <fieldset className="flex flex-col gap-1">
            <legend className="mb-1 text-sm font-medium">{t(text.schools)}</legend>
            {schools.map((school) => (
              <label key={school.id} className="flex min-h-11 items-center gap-3">
                <input type="checkbox" name="schoolIds" value={school.id} defaultChecked={school.id === defaultSchoolId} className="size-5" />
                {school.name}
              </label>
            ))}
          </fieldset>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <DialogFooter>
            <Button type="button" variant="outline" className="h-11" onClick={onClose}>{accessMessages.common.cancel}</Button>
            <Button type="submit" className="h-11" loading={busy}>{busy ? accessMessages.common.sending : text.invite}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

function RoleDialog({ member, roles, roleLabel, audiences, saving, onClose, onSave }: {
  member: TeamMember
  roles: SchoolRole[]
  roleLabel: (r: SchoolRole) => string
  audiences: { id: string; name: string }[]
  onClose: () => void
  saving: boolean
  onSave: (role: SchoolRole, seesAllClasses: boolean, audienceIds: string[]) => void
}) {
  const t = useText()
  const [role, setRole] = useState<SchoolRole>(member.role)
  const [seesAll, setSeesAll] = useState(member.seesAllClasses)
  const [served, setServed] = useState<string[]>(member.audienceIds ?? [])

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{text.editRole}</DialogTitle>
          <DialogDescription>{member.fullName}</DialogDescription>
        </DialogHeader>
        <div className="flex flex-col gap-4">
          <FormField id="member-role" label={text.role}>
            {(p) => (
              <select {...p} value={role} onChange={(e) => setRole(e.target.value as SchoolRole)}
                className="h-11 rounded-md border border-input bg-background px-3 text-base focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none">
                {roles.map((r) => <option key={r} value={r}>{roleLabel(r)}</option>)}
              </select>
            )}
          </FormField>
          {role === "coordinator" && (
            <label className="flex min-h-11 items-start gap-3">
              <input type="checkbox" checked={seesAll} onChange={(e) => setSeesAll(e.target.checked)} className="mt-1 size-5" />
              <span className="flex flex-col">
                <span>{t(text.seesAllClasses)}</span>
                <span className="text-sm text-muted-foreground">{t(text.seesAllClassesHelp)}</span>
              </span>
            </label>
          )}
          {audiences.length > 0 && (
            <fieldset className="flex flex-col gap-1">
              <legend className="mb-1 text-sm font-medium">{t("{Terms:audience} atendid{g:audience|os|as}")}</legend>
              {audiences.map((a) => (
                <label key={a.id} className="flex min-h-11 items-center gap-3">
                  <input type="checkbox" className="size-5" checked={served.includes(a.id)}
                    onChange={(e) => setServed(e.target.checked ? [...served, a.id] : served.filter((x) => x !== a.id))} />
                  {a.name}
                </label>
              ))}
            </fieldset>
          )}
        </div>
        <DialogFooter>
          <Button variant="outline" className="h-11" onClick={onClose}>{accessMessages.common.cancel}</Button>
          <Button className="h-11" loading={saving} onClick={() => onSave(role, seesAll, served)}>{accessMessages.common.save}</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
