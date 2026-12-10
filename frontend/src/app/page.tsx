import { Suspense } from "react"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { format, messages } from "@/messages/pt-BR"
import { ApiStatus, ApiStatusFallback } from "./api-status"

export default function Home() {
  return (
    <main className="mx-auto flex w-full max-w-3xl flex-1 flex-col gap-8 px-4 py-12 sm:px-6 sm:py-16">
      <header className="flex min-w-0 flex-col gap-2">
        <h1 className="font-heading text-3xl font-semibold tracking-tight text-balance">
          {format(messages.home.title, {
            productName: messages.product.defaultName,
          })}
        </h1>
        <p className="text-base text-muted-foreground">
          {messages.home.description}
        </p>
      </header>

      <Card className="w-full max-w-md">
        <CardHeader>
          <CardTitle>
            <h2>{messages.apiStatus.title}</h2>
          </CardTitle>
        </CardHeader>
        <CardContent aria-live="polite">
          <Suspense fallback={<ApiStatusFallback />}>
            <ApiStatus />
          </Suspense>
        </CardContent>
      </Card>
    </main>
  )
}
