import { Suspense } from "react"
import { PageBody, PageHeader } from "@/components/page-header"
import { schoolApi } from "@/lib/access"
import { getText } from "@/lib/tenant"
import { messages } from "@/messages/pt-BR"
import { ModuleEditor, type ManagedModule } from "./module-editor"
import { TrackView, type Track } from "./track-view"
import { LoadingState } from "@/components/ui/spinner"

export const metadata = { title: messages.shell.adminItems.certification }

/** Certification track (tasks 082-084): the member's own track, and the module editor for who manages content. */
export default function CertificationPage() {
  return (
    <PageBody>
      <Suspense fallback={<LoadingState className="min-h-60" />}>
        <Content />
      </Suspense>
    </PageBody>
  )
}

async function Content() {
  const [{ school, api }, t] = await Promise.all([schoolApi("viewCertification"), getText()])
  const canManage = school.permissions.includes("manageLibrary")
  const [track, modules] = await Promise.all([
    api.get<Track>("/api/certification/me"),
    canManage ? api.get<ManagedModule[]>("/api/certification/modules") : Promise.resolve(null),
  ])
  if (!track.ok) throw new Error("Could not load the track.")

  return (
    <>
      <PageHeader title={t(messages.shell.adminItems.certification)}
        description="Conclua os módulos em ordem: cada quiz aprovado libera o próximo. No fim, emita seu certificado." />
      <TrackView track={track.data} />
      {modules?.ok && <ModuleEditor modules={modules.data} />}
    </>
  )
}
