/** Branding of the tenant, as returned by GET /api/tenant (validated by the API domain). */

/** Slug of the platform operator's own tenant: default theme, and the client console is its only screen (the API refuses brand changes). */
export const PLATFORM_OPERATOR_SLUG = "plataforma"

export type Theme = {
  primary: string | null
  primaryForeground: string | null
  accent: string | null
  accentForeground: string | null
  radius: "square" | "medium" | "rounded"
  font: string
  sidebar: string | null
  /** Text color the sidebar uses: chosen by the tenant or derived from `sidebar`. */
  sidebarForeground: string | null
}

export type Gender = "masculine" | "feminine"

export type Term = { singular: string; plural: string; gender: Gender }

export type ModuleKey =
  | "dashboard"
  | "students"
  | "schedule"
  | "evaluations"
  | "library"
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
    /** Sidebar text color chosen by the tenant; null when derived from the background. */
    sidebarForeground: string | null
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
  Object.assign(vars, sidebarVars(theme.sidebar, theme.sidebarForeground))
  vars["--radius"] = RADIUS[theme.radius] ?? RADIUS.medium

  const body = Object.entries(vars)
    .map(([key, value]) => `${key}:${value}`)
    .join(";")
  return `:root{${body}}`
}

/**
 * Sidebar tokens from its two colors. Hover/active backgrounds and borders are the text color mixed into the
 * background, so they follow any pair the tenant picks. The focus ring uses the text color: the primary may
 * vanish over a colored sidebar.
 */
export function sidebarVars(background: string | null, foreground: string | null): Record<string, string> {
  const bg = background && HEX.test(background) ? background : null
  const fg = foreground && HEX.test(foreground) ? foreground : null
  const vars: Record<string, string> = {}
  if (fg) {
    vars["--sidebar-foreground"] = fg
    vars["--sidebar-accent-foreground"] = fg
  }
  if (bg && fg) {
    vars["--sidebar"] = bg
    vars["--sidebar-accent"] = `color-mix(in oklab, ${fg} 16%, ${bg})`
    vars["--sidebar-border"] = `color-mix(in oklab, ${fg} 18%, ${bg})`
    vars["--sidebar-ring"] = fg
    // The active item is a filled pill: over a colored sidebar the primary may vanish, so it inverts the pair.
    vars["--sidebar-primary"] = fg
    vars["--sidebar-primary-foreground"] = bg
  }
  return vars
}
