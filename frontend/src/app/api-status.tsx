import { connection } from "next/server"
import { createApiClient } from "@/lib/api/client"
import { messages } from "@/messages/pt-BR"

const api = createApiClient()

/** Reads /health at request time. Rendered inside <Suspense> by the page. */
export async function ApiStatus() {
  await connection() // status is per request, never part of the prerendered shell
  const result = await api.get("/health")

  if (result.ok) {
    return (
      <p className="flex items-center gap-2 text-sm">
        <span aria-hidden className="size-2 shrink-0 rounded-full bg-primary" />
        {messages.apiStatus.online}
      </p>
    )
  }

  return (
    <div className="flex flex-col gap-1">
      <p className="flex items-center gap-2 text-sm font-medium text-destructive">
        <span
          aria-hidden
          className="size-2 shrink-0 rounded-full bg-destructive"
        />
        {messages.apiStatus.offline}
      </p>
      <p className="text-sm text-muted-foreground">
        {messages.apiStatus.offlineDetail}
      </p>
    </div>
  )
}

export function ApiStatusFallback() {
  return (
    <p className="text-sm text-muted-foreground">
      {messages.apiStatus.checking}
    </p>
  )
}
