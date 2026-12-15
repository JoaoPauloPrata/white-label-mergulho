/** Branding of the tenant, as returned by GET /api/tenant (validated by the API domain). */

export type Theme = {
  primary: string | null
  primaryForeground: string | null
  accent: string | null
  accentForeground: string | null
  radius: "square" | "medium" | "rounded"
  font: string
}

export type Gender = "masculine" | "feminine"

export type Term = { singular: string; plural: string; gender: Gender }

export type ModuleKey =
  | "dashboard"
  | "students"
  | "schedule"
  | "evaluations"
  | "library"
  | "familyContent"
  | "team"
  | "wall"
  | "settings"
  | "integrations"

export type TermKey =
  | "student"
  | "classGroup"
  | "level"
  | "lesson"
  | "teacher"
  | "coordinator"
  | "manager"
  | "school"
  | "location"
  | "audience"
  | "evaluation"
  | "competency"
  | "guardian"

export type Branding = {
  productName: string
  version: number
  theme: Theme
  assets: {
    logo: string | null
    favicon: string | null
    loginImage: string | null
  }
  moduleLabels: Record<ModuleKey, string>
  terms: Record<TermKey, Term>
  overrides: {
    productName: string | null
    moduleLabels: Partial<Record<ModuleKey, string>>
    terms: Partial<Record<TermKey, Term>>
    allowedFonts: string[]
    defaultModuleLabels: Record<ModuleKey, string>
    defaultTerms: Record<TermKey, Term>
  }
}

const HEX = /^#[0-9a-f]{6}$/

const RADIUS: Record<Theme["radius"], string> = {
  square: "0rem",
  medium: "0.625rem",
  rounded: "1rem",
}

/**
 * CSS for :root from a fixed map of known tokens (guide 08 §8). Only values that match the expected format
 * get in, even though the API already validated them: nothing free-form from the tenant reaches the CSS.
 * Unset colors keep the neutral defaults of globals.css.
 */
export function themeCss(theme: Theme): string {
  const vars: Record<string, string> = {}
  const color = (value: string | null, ...tokens: string[]) => {
    if (value && HEX.test(value)) tokens.forEach((t) => (vars[t] = value))
  }

  color(theme.primary, "--primary", "--ring", "--sidebar-primary", "--sidebar-ring")
  color(
    theme.primaryForeground,
    "--primary-foreground",
    "--sidebar-primary-foreground",
  )
  color(theme.accent, "--secondary")
  color(theme.accentForeground, "--secondary-foreground")
  vars["--radius"] = RADIUS[theme.radius] ?? RADIUS.medium

  const body = Object.entries(vars)
    .map(([key, value]) => `${key}:${value}`)
    .join(";")
  return `:root{${body}}`
}
