import Link from "next/link"
import { Suspense } from "react"
import { getCurrentTenant, getText } from "@/lib/tenant"
import { accessMessages } from "@/messages/access.pt-BR"
import { messages } from "@/messages/pt-BR"
import { LoginForm } from "./login-form"
import { LoadingState } from "@/components/ui/spinner"

export const metadata = { title: messages.login.title }

/** Login with the brand of the tenant: logo, product name and optional side image (task 011). */
export default function LoginPage() {
  return (
    <div className="grid flex-1 bg-[radial-gradient(ellipse_at_top_left,color-mix(in_oklab,var(--primary)_14%,transparent),transparent_60%)] lg:grid-cols-2">
      <main className="mx-auto flex w-full max-w-md flex-col justify-center px-4 py-12">
        <div className="flex flex-col gap-6 rounded-3xl bg-card p-6 shadow-raised ring-1 ring-border/60 sm:p-8">
          <Suspense fallback={<LoadingState className="min-h-20" />}>
            <BrandHeader />
          </Suspense>

          {/* Reads ?erro= from the URL, so it renders at request time. */}
          <Suspense>
            <LoginForm />
          </Suspense>

          <nav className="flex flex-col gap-1 text-sm">
            <Link
              href="/signup"
              className="inline-flex min-h-11 items-center underline underline-offset-4"
            >
              {accessMessages.loginLinks.invited}
            </Link>
            <Link
              href="/reset-password"
              className="inline-flex min-h-11 items-center underline underline-offset-4"
            >
              {accessMessages.loginLinks.resetCode}
            </Link>
          </nav>

          <Suspense>
            <NoSelfSignup />
          </Suspense>
        </div>
      </main>
      <Suspense>
        <SideImage />
      </Suspense>
    </div>
  )
}

async function BrandHeader() {
  const [resolution, t] = await Promise.all([getCurrentTenant(), getText()])
  const branding =
    resolution.status === "ok" ? resolution.tenant.branding : null

  return (
    <header className="flex flex-col gap-4">
      {branding?.assets.logo && (
        // eslint-disable-next-line @next/next/no-img-element
        <img
          src={branding.assets.logo}
          alt={branding.productName}
          className="h-12 w-auto max-w-full self-start object-contain"
        />
      )}
      <div className="flex flex-col gap-2">
        <h1 className="font-heading text-2xl font-semibold tracking-tight text-balance">
          {branding
            ? `${messages.login.title} · ${branding.productName}`
            : messages.login.title}
        </h1>
        <p className="text-base text-muted-foreground">
          {t(messages.login.description)}
        </p>
      </div>
    </header>
  )
}

async function NoSelfSignup() {
  const t = await getText()
  return (
    <p className="text-sm text-muted-foreground">
      {t(messages.login.noSelfSignup)}
    </p>
  )
}

async function SideImage() {
  const resolution = await getCurrentTenant()
  const image =
    resolution.status === "ok"
      ? resolution.tenant.branding.assets.loginImage
      : null
  if (!image) return null

  return (
    <div className="relative m-4 hidden overflow-hidden rounded-3xl bg-muted shadow-raised lg:block">
      {/* Decorative: the login form carries all the information. */}
      {/* eslint-disable-next-line @next/next/no-img-element */}
      <img
        src={image}
        alt=""
        className="absolute inset-0 size-full object-cover"
      />
    </div>
  )
}
