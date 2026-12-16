import type { Permission } from "./access"
import type { ModuleKey } from "./branding"

export type NavGroup = "main" | "content" | "school" | "admin"

export type NavItem = {
  /** Label comes from the tenant module labels when set; otherwise from `label` in the catalog. */
  module?: ModuleKey
  label?: string
  href: string
  icon: string
  group: NavGroup
  /** Permission in the active school. Ignored for admin items. */
  permission?: Permission
  /** Tenant (or platform) admins only. */
  adminOnly?: boolean
  /** Platform admins only. */
  platformOnly?: boolean
}

/**
 * Menu of the app shell (task 026). Items show only when the active school role has the permission: the API
 * refuses the same actions (docs/autorizacao.md), the menu only hides them. Modules are added here as their
 * pages are built.
 */
export const NAV_ITEMS: NavItem[] = [
  { module: "dashboard", href: "/", icon: "layout-dashboard", group: "main", permission: "viewDashboard" },
  { module: "students", href: "/students", icon: "users", group: "main", permission: "viewStudents" },
  { module: "schedule", href: "/schedule", icon: "calendar-days", group: "main", permission: "viewSchedule" },
  { module: "evaluations", href: "/evaluations", icon: "clipboard-check", group: "main", permission: "viewEvaluations" },
  { label: "reports", href: "/reports", icon: "file-bar-chart", group: "main", permission: "viewStudents" },
  { module: "library", href: "/library", icon: "library", group: "content", permission: "viewLibrary" },
  { module: "familyContent", href: "/family-content", icon: "heart-handshake", group: "content", permission: "viewFamilyContent" },
  { label: "certification", href: "/certification", icon: "award", group: "content", permission: "viewCertification" },
  { module: "wall", href: "/wall", icon: "megaphone", group: "content", permission: "viewWall" },
  { module: "team", href: "/team", icon: "contact", group: "school", permission: "viewTeam" },
  { module: "settings", href: "/settings", icon: "settings", group: "school", permission: "manageSchoolSettings" },
  { module: "integrations", href: "/integrations", icon: "plug", group: "school", permission: "manageIntegrations" },
  { label: "schools", href: "/schools", icon: "building-2", group: "admin", adminOnly: true },
  { label: "levels", href: "/levels", icon: "layers", group: "admin", adminOnly: true },
  { label: "branding", href: "/branding", icon: "palette", group: "admin", adminOnly: true },
  { label: "platform", href: "/platform", icon: "globe", group: "admin", adminOnly: true, platformOnly: true },
]

/** Modules with pages already built. The others stay out of the menu until they exist. */
export const AVAILABLE_HREFS = new Set<string>(["/", "/students", "/schedule", "/evaluations", "/wall", "/library", "/family-content", "/certification", "/reports", "/team", "/settings", "/integrations", "/schools", "/levels", "/branding", "/platform"])
