import { Suspense } from "react"
import { PublicPage } from "@/components/public-page"
import { accessMessages } from "@/messages/access.pt-BR"
import { ResetForm } from "./reset-form"

export const metadata = { title: accessMessages.reset.title }

/** Password reset with the code issued by a manager (task 023). */
export default function ResetPasswordPage() {
  return (
    <Suspense>
      <PublicPage title={accessMessages.reset.title}>
        <ResetForm />
      </PublicPage>
    </Suspense>
  )
}
