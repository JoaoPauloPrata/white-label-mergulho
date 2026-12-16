import { BlockedScreen } from "@/components/shell/blocked-screen"
import { messages } from "@/messages/pt-BR"

export const metadata = { title: messages.blocked.denied.title }

export default function AccessDeniedPage() {
  return <BlockedScreen kind="denied" />
}
