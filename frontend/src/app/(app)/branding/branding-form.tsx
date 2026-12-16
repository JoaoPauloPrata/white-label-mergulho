"use client"

import { useRouter } from "next/navigation"
import { useState, type FormEvent } from "react"
import { toast } from "sonner"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { createBrowserApiClient } from "@/lib/api/browser"
import { sidebarVars, type Branding, type Gender, type ModuleKey, type Term, type TermKey, type Theme } from "@/lib/branding"
import { renderTerms } from "@/lib/vocabulary"
import { messages } from "@/messages/pt-BR"
import { AssetField } from "./asset-field"

const text = messages.branding
const HEX = /^#[0-9a-fA-F]{6}$/
// Same values as the API domain (TenantBranding): default sidebar background and the AA minimum.
const DEFAULT_SIDEBAR = "#fafafa"
const MIN_TEXT_CONTRAST = 4.5
const MODULE_KEYS: ModuleKey[] = [
  "dashboard",
  "students",
  "schedule",
  "evaluations",
  "library",
  "familyContent",
  "team",
  "wall",
  "settings",
  "integrations",
]
const TERM_KEYS = Object.keys(text.termNames) as TermKey[]

type TermInput = { singular: string; plural: string; gender: Gender }

export function BrandingForm({ branding }: { branding: Branding }) {
  const router = useRouter()
  const { overrides } = branding
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const [productName, setProductName] = useState(overrides.productName ?? "")
  const [primary, setPrimary] = useState(branding.theme.primary ?? "")
  const [accent, setAccent] = useState(branding.theme.accent ?? "")
  const [sidebar, setSidebar] = useState(branding.theme.sidebar ?? "")
  const [sidebarForeground, setSidebarForeground] = useState(overrides.sidebarForeground ?? "")
  const [radius, setRadius] = useState<Theme["radius"]>(branding.theme.radius)
  const [labels, setLabels] = useState<Record<string, string>>(() =>
    Object.fromEntries(MODULE_KEYS.map((k) => [k, overrides.moduleLabels[k] ?? ""])),
  )
  const [terms, setTerms] = useState<Record<string, TermInput>>(() =>
    Object.fromEntries(
      TERM_KEYS.map((k) => [k, overrides.terms[k] ?? { singular: "", plural: "", gender: overrides.defaultTerms[k].gender }]),
    ),
  )

  // Preview uses only what would be accepted: invalid hex keeps the default.
  const previewTerms = Object.fromEntries(
    TERM_KEYS.map((k) => [k, terms[k].singular.trim() && terms[k].plural.trim() ? terms[k] : overrides.defaultTerms[k]]),
  ) as Record<TermKey, Term>

  const validSidebar = HEX.test(sidebar) ? sidebar.toLowerCase() : null
  const validSidebarForeground = HEX.test(sidebarForeground) ? sidebarForeground.toLowerCase() : null
  // Same rule the API applies on save; shown early so the admin does not wait for the error.
  const sidebarContrastTooLow =
    !!validSidebarForeground &&
    contrast(validSidebarForeground, validSidebar ?? DEFAULT_SIDEBAR) < MIN_TEXT_CONTRAST

  async function submit(event: FormEvent) {
    event.preventDefault()
    setSaving(true)
    setError(null)

    const result = await createBrowserApiClient().put("/api/tenant/branding", {
      productName: productName.trim() || null,
      primaryColor: primary || null,
      accentColor: accent || null,
      sidebarColor: sidebar || null,
      sidebarForeground: sidebarForeground || null,
      radius,
      font: branding.theme.font,
      moduleLabels: labels,
      terms: Object.fromEntries(
        TERM_KEYS.map((k) => [k, terms[k].singular.trim() ? terms[k] : null]),
      ),
    })

    setSaving(false)
    if (!result.ok) {
      const fields = Object.values(result.error.fieldErrors).flat()
      setError(fields.length ? fields.join(" ") : result.error.title)
      return
    }

    toast.success(text.saved)
    router.refresh()
  }

  return (
    <div className="grid min-w-0 gap-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,20rem)]">
      <form onSubmit={submit} className="flex min-w-0 flex-col gap-6" noValidate>
        <Card>
          <CardHeader>
            <CardTitle><h2>{text.identity}</h2></CardTitle>
          </CardHeader>
          <CardContent className="flex flex-col gap-5">
            <Field id="productName" label={text.productName} help={text.productNameHelp}>
              <Input
                id="productName"
                value={productName}
                onChange={(e) => setProductName(e.target.value)}
                maxLength={60}
                placeholder={branding.productName}
                className="h-11 text-base"
                aria-describedby="productName-help"
              />
            </Field>
            <ColorField id="primary" label={text.primaryColor} help={text.primaryColorHelp} value={primary} onChange={setPrimary} />
            <ColorField id="accent" label={text.accentColor} help={text.accentColorHelp} value={accent} onChange={setAccent} />
            <ColorField id="sidebar" label={text.sidebarColor} help={text.sidebarColorHelp} value={sidebar} onChange={setSidebar} />
            <ColorField
              id="sidebarForeground"
              label={text.sidebarForeground}
              help={text.sidebarForegroundHelp}
              value={sidebarForeground}
              onChange={setSidebarForeground}
              error={sidebarContrastTooLow ? text.sidebarContrastTooLow : undefined}
            />
            <fieldset className="flex flex-col gap-2">
              <legend className="mb-2 text-sm font-medium">{text.radius}</legend>
              <div className="flex flex-wrap gap-2">
                {(["square", "medium", "rounded"] as const).map((option) => (
                  <label
                    key={option}
                    className="flex h-11 cursor-pointer items-center gap-2 rounded-md border px-4 has-checked:border-primary has-checked:bg-muted has-focus-visible:ring-2 has-focus-visible:ring-ring"
                  >
                    <input
                      type="radio"
                      name="radius"
                      value={option}
                      checked={radius === option}
                      onChange={() => setRadius(option)}
                      className="sr-only"
                    />
                    {text.radiusOptions[option]}
                  </label>
                ))}
              </div>
            </fieldset>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle><h2>{text.moduleLabels}</h2></CardTitle>
            <CardDescription>{text.moduleLabelsHelp}</CardDescription>
          </CardHeader>
          <CardContent className="grid gap-4 sm:grid-cols-2">
            {MODULE_KEYS.map((key) => (
              <Field key={key} id={`label-${key}`} label={overrides.defaultModuleLabels[key]}>
                <Input
                  id={`label-${key}`}
                  value={labels[key]}
                  maxLength={40}
                  placeholder={overrides.defaultModuleLabels[key]}
                  onChange={(e) => setLabels((l) => ({ ...l, [key]: e.target.value }))}
                  className="h-11 text-base"
                />
              </Field>
            ))}
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle><h2>{text.vocabulary}</h2></CardTitle>
            <CardDescription>{text.vocabularyHelp}</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-4">
            {TERM_KEYS.map((key) => {
              const fallback = overrides.defaultTerms[key]
              const value = terms[key]
              const set = (patch: Partial<TermInput>) =>
                setTerms((all) => ({ ...all, [key]: { ...all[key], ...patch } }))
              return (
                <fieldset key={key} className="grid gap-3 rounded-md border p-3 sm:grid-cols-[1fr_1fr_10rem]">
                  <legend className="px-1 text-sm font-medium">{text.termNames[key]}</legend>
                  <Field id={`term-${key}-s`} label={text.singular}>
                    <Input id={`term-${key}-s`} value={value.singular} maxLength={40} placeholder={fallback.singular}
                      onChange={(e) => set({ singular: e.target.value })} className="h-11 text-base" />
                  </Field>
                  <Field id={`term-${key}-p`} label={text.plural}>
                    <Input id={`term-${key}-p`} value={value.plural} maxLength={40} placeholder={fallback.plural}
                      onChange={(e) => set({ plural: e.target.value })} className="h-11 text-base" />
                  </Field>
                  <Field id={`term-${key}-g`} label={text.gender}>
                    <select
                      id={`term-${key}-g`}
                      value={value.gender}
                      onChange={(e) => set({ gender: e.target.value as Gender })}
                      className="h-11 rounded-md border border-input bg-background px-3 text-base focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
                    >
                      <option value="masculine">{text.genders.masculine}</option>
                      <option value="feminine">{text.genders.feminine}</option>
                    </select>
                  </Field>
                </fieldset>
              )
            })}
          </CardContent>
        </Card>

        {error && (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        )}
        <div className="sticky bottom-0 -mx-1 bg-background/95 px-1 py-3 backdrop-blur">
          <Button type="submit" className="h-11 w-full px-6 text-base sm:w-auto" disabled={saving}>
            {saving ? text.saving : text.save}
          </Button>
        </div>
      </form>

      <aside className="flex min-w-0 flex-col gap-6">
        <Preview
          productName={productName.trim() || branding.productName}
          primary={HEX.test(primary) ? primary.toLowerCase() : null}
          accent={HEX.test(accent) ? accent.toLowerCase() : null}
          radius={radius}
          sidebar={validSidebar}
          sidebarForeground={validSidebarForeground ?? (validSidebar ? readableOn(validSidebar) : null)}
          logo={branding.assets.logo}
          example={renderTerms(text.previewExample, previewTerms)}
        />
        <Card>
          <CardHeader>
            <CardTitle><h2>{text.images}</h2></CardTitle>
            <CardDescription>{text.imageHelp}</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-5">
            <AssetField asset="logo" url={branding.assets.logo} />
            <AssetField asset="favicon" url={branding.assets.favicon} />
            <AssetField asset="loginImage" url={branding.assets.loginImage} />
          </CardContent>
        </Card>
      </aside>
    </div>
  )
}

function Field({ id, label, help, children }: { id: string; label: string; help?: string; children: React.ReactNode }) {
  return (
    <div className="flex min-w-0 flex-col gap-2">
      <Label htmlFor={id}>{label}</Label>
      {children}
      {help && <p id={`${id}-help`} className="text-sm text-muted-foreground">{help}</p>}
    </div>
  )
}

function ColorField({ id, label, help, value, onChange, error }: {
  id: string
  label: string
  help: string
  value: string
  onChange: (value: string) => void
  error?: string
}) {
  return (
    <Field id={id} label={label} help={help}>
      <div className="flex flex-wrap items-center gap-2">
        <input
          type="color"
          aria-label={label}
          value={HEX.test(value) ? value : "#000000"}
          onChange={(e) => onChange(e.target.value)}
          className="h-11 w-14 cursor-pointer rounded-md border bg-background p-1"
        />
        <Input
          id={id}
          value={value}
          onChange={(e) => onChange(e.target.value.trim())}
          placeholder="#000000"
          maxLength={7}
          spellCheck={false}
          aria-label={messages.branding.colorHex.replace("{field}", label)}
          aria-describedby={error ? `${id}-help ${id}-error` : `${id}-help`}
          aria-invalid={(value !== "" && !HEX.test(value)) || !!error}
          className="h-11 w-32 font-mono text-base"
        />
        {value && (
          <Button type="button" variant="ghost" className="h-11" onClick={() => onChange("")}>
            {messages.branding.clearColor}
          </Button>
        )}
      </div>
      {error && (
        <p id={`${id}-error`} role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
    </Field>
  )
}

/** Scoped preview: the CSS variables are set only on this box, with validated hex values. */
function Preview({ productName, primary, accent, radius, sidebar, sidebarForeground, logo, example }: {
  productName: string
  primary: string | null
  accent: string | null
  radius: Theme["radius"]
  sidebar: string | null
  sidebarForeground: string | null
  logo: string | null
  example: string
}) {
  const style: Record<string, string> = {
    "--radius": radius === "square" ? "0rem" : radius === "rounded" ? "1rem" : "0.625rem",
  }
  if (primary) {
    style["--primary"] = primary
    style["--primary-foreground"] = readableOn(primary)
  }
  if (accent) {
    style["--secondary"] = accent
    style["--secondary-foreground"] = readableOn(accent)
  }
  Object.assign(style, sidebarVars(sidebar, sidebarForeground))

  return (
    <Card style={style as React.CSSProperties}>
      <CardHeader>
        <CardTitle><h2>{messages.branding.preview}</h2></CardTitle>
      </CardHeader>
      <CardContent className="flex flex-col gap-4">
        <p className="truncate font-heading text-lg font-semibold">{productName}</p>
        <p className="text-sm text-muted-foreground">{example}</p>
        <div className="flex flex-wrap gap-2">
          <Button type="button" className="h-11">{messages.branding.previewButton}</Button>
          <Button type="button" variant="secondary" className="h-11">{messages.branding.previewSecondary}</Button>
        </div>
        <div aria-hidden className="overflow-hidden rounded-md border bg-sidebar text-sidebar-foreground">
          <div className="flex h-20 items-center justify-center border-b border-sidebar-border px-3">
            {logo ? (
              // eslint-disable-next-line @next/next/no-img-element
              <img src={logo} alt="" className="max-h-14 w-auto max-w-full object-contain" />
            ) : (
              <span className="line-clamp-2 text-center font-heading text-lg leading-tight font-semibold">
                {productName}
              </span>
            )}
          </div>
          <div className="flex flex-col gap-1 p-2 text-sm">
            <span className="rounded-md bg-sidebar-accent px-2 py-2 font-medium text-sidebar-accent-foreground">
              {messages.branding.previewSidebarActive}
            </span>
            <span className="px-2 py-2">{messages.branding.previewSidebarItem}</span>
          </div>
        </div>
      </CardContent>
    </Card>
  )
}

// Same rules as the API (HexColor / TenantBranding.ReadableTextOn): the API recomputes and validates on save.
function luminance(hex: string): number {
  const channel = (i: number) => {
    const c = parseInt(hex.slice(i, i + 2), 16) / 255
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
  }
  return 0.2126 * channel(1) + 0.7152 * channel(3) + 0.0722 * channel(5)
}

function contrast(a: string, b: string): number {
  const [x, y] = [luminance(a), luminance(b)]
  return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05)
}

function readableOn(hex: string): string {
  return contrast(hex, "#ffffff") >= contrast(hex, "#000000") ? "#ffffff" : "#000000"
}
