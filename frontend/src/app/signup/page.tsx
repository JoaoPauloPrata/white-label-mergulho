import { Suspense } from "react"
import { PublicPage } from "@/components/public-page"
import { accessMessages } from "@/messages/access.pt-BR"
import { SignupForm } from "./signup-form"

export const metadata = { title: accessMessages.signup.title }

/** Registration by invitation (task 022): e-mail + code, then personal data and password. */
export default function SignupPage() {
  return (
    <Suspense>
      <PublicPage title={accessMessages.signup.title}>
        <SignupForm />
      </PublicPage>
    </Suspense>
  )
}
