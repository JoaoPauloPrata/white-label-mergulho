"use client"

import {
  Award,
  Building2,
  ChevronsLeft,
  CalendarDays,
  ClipboardCheck,
  FileBarChart,
  Contact,
  Globe,
  Layers,
  LayoutDashboard,
  Library,
  Megaphone,
  Palette,
  Plug,
  Settings,
  Users,
  type LucideIcon,
} from "lucide-react"
import Link from "next/link"
import { usePathname } from "next/navigation"
import { useBranding, useText } from "@/components/branding-provider"
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupContent,
  SidebarGroupLabel,
  SidebarHeader,
  SidebarInset,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarProvider,
  SidebarTrigger,
  useSidebar,
} from "@/components/ui/sidebar"
import type { MySchool, MySchools } from "@/lib/access"
import type { CurrentUser } from "@/lib/user"
import { AVAILABLE_HREFS, NAV_ITEMS, type NavGroup, type NavItem } from "@/lib/navigation"
import { messages } from "@/messages/pt-BR"
import { NotificationBell } from "./notification-bell"
import { SchoolProvider } from "./school-context"
import { SchoolSwitcher } from "./school-switcher"
import { UserMenu } from "./user-menu"

const ICONS: Record<string, LucideIcon> = {
  "layout-dashboard": LayoutDashboard,
  award: Award,
  "file-bar-chart": FileBarChart,
  users: Users,
  "calendar-days": CalendarDays,
  "clipboard-check": ClipboardCheck,
  library: Library,
  megaphone: Megaphone,
  contact: Contact,
  settings: Settings,
  plug: Plug,
  "building-2": Building2,
  layers: Layers,
  globe: Globe,
  palette: Palette,
}

const GROUPS: NavGroup[] = ["main", "content", "school", "admin"]

/**
 * The single frame of the signed-in pages (task 026): collapsible sidebar that becomes a drawer below 768px,
 * top bar with the school selector and the account menu.
 */
/**
 * Brand area at the top of the sidebar: the logo large and centered, like a letterhead. Collapsed to icons,
 * the sidebar shows only the navigation (no brand area).
 */
function SidebarLogo() {
  const { productName, assets } = useBranding()

  return (
    <Link
      href="/"
      aria-label={productName}
      className="flex h-24 min-w-0 items-center justify-center rounded-md px-3 py-2 ring-sidebar-ring outline-hidden focus-visible:ring-2"
    >
      {/* Same-origin assets served by the API; the link carries the product name. */}
      {assets.logo ? (
        // eslint-disable-next-line @next/next/no-img-element
        <img src={assets.logo} alt="" className="max-h-20 w-auto max-w-full object-contain" />
      ) : (
        <span className="line-clamp-2 text-center font-heading text-xl leading-tight font-semibold break-words">
          {productName}
        </span>
      )}
    </Link>
  )
}

/**
 * Collapse/expand control at the foot of the desktop sidebar, a menu item like the others. The arrow points
 * where the sidebar will go. On mobile the sidebar is a drawer opened from the top bar, so this is not shown.
 */
function SidebarCollapseButton() {
  const { isMobile, state, toggleSidebar } = useSidebar()
  if (isMobile) return null

  const expanded = state === "expanded"
  const text = expanded ? messages.shell.collapseMenu : messages.shell.expandMenu
  return (
    <SidebarMenu>
      <SidebarMenuItem>
        <SidebarMenuButton onClick={toggleSidebar} tooltip={text} aria-expanded={expanded} className="h-11">
          <ChevronsLeft
            aria-hidden
            className={`transition-transform duration-200 motion-reduce:transition-none ${expanded ? "" : "rotate-180"}`}
          />
          <span>{text}</span>
        </SidebarMenuButton>
      </SidebarMenuItem>
    </SidebarMenu>
  )
}

export function AppShell({
  user,
  mine,
  activeSchool,
  isPlatformOperator,
  children,
}: {
  user: CurrentUser
  mine: MySchools
  activeSchool: MySchool | null
  /** Tenant of the platform operator: the client console is its only menu item. */
  isPlatformOperator: boolean
  children: React.ReactNode
}) {
  const t = useText()
  const branding = useBranding()
  const pathname = usePathname()
  const isAdmin = mine.isTenantAdmin || mine.isPlatformAdmin

  const visible = (item: NavItem) => {
    if (!AVAILABLE_HREFS.has(item.href)) return false
    if (item.platformOnly) return mine.isPlatformAdmin
    // The operator's tenant has no schools, levels or brand: the client console is all it shows.
    if (isPlatformOperator) return false
    if (item.adminOnly) return isAdmin
    return !!activeSchool && (!item.permission || activeSchool.permissions.includes(item.permission))
  }

  const label = (item: NavItem) =>
    item.module
      ? branding.moduleLabels[item.module]
      : t(messages.shell.adminItems[item.label as keyof typeof messages.shell.adminItems])

  const isActive = (href: string) => (href === "/" ? pathname === "/" : pathname.startsWith(href))

  return (
    <SchoolProvider school={activeSchool}>
      <a
        href="#main"
        className="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-50 focus:rounded-md focus:bg-background focus:px-4 focus:py-2"
      >
        {messages.shell.skipToContent}
      </a>
      <SidebarProvider>
        <Sidebar collapsible="icon">
          <SidebarHeader className="border-b border-sidebar-border group-data-[collapsible=icon]:hidden">
            <SidebarLogo />
          </SidebarHeader>
          <SidebarContent>
            {GROUPS.map((group) => {
              const items = NAV_ITEMS.filter((i) => i.group === group && visible(i))
              if (items.length === 0) return null
              return (
                <SidebarGroup key={group}>
                  <SidebarGroupLabel>{t(messages.shell.groups[group])}</SidebarGroupLabel>
                  <SidebarGroupContent>
                    <SidebarMenu>
                      {items.map((item) => {
                        const Icon = ICONS[item.icon]
                        const text = label(item)
                        return (
                          <SidebarMenuItem key={item.href}>
                            <SidebarMenuButton
                              isActive={isActive(item.href)}
                              tooltip={text}
                              className="h-11"
                              render={<Link href={item.href} />}
                            >
                              {Icon && <Icon aria-hidden />}
                              <span>{text}</span>
                            </SidebarMenuButton>
                          </SidebarMenuItem>
                        )
                      })}
                    </SidebarMenu>
                  </SidebarGroupContent>
                </SidebarGroup>
              )
            })}
          </SidebarContent>
          <SidebarFooter className="border-t border-sidebar-border">
            <SidebarCollapseButton />
          </SidebarFooter>
        </Sidebar>
        <SidebarInset className="min-w-0">
          <header className="sticky top-0 z-10 flex h-16 items-center gap-2 bg-background/85 px-2 backdrop-blur-md sm:px-4">
            {/* Mobile only: on desktop the control lives inside the sidebar (SidebarCollapseButton). */}
            <SidebarTrigger
              className="size-11 md:hidden"
              labels={{ expand: messages.shell.expandMenu, collapse: messages.shell.collapseMenu }}
            />
            <div className="min-w-0 flex-1">
              <SchoolSwitcher schools={mine.schools} active={activeSchool} />
            </div>
            <NotificationBell />
            <UserMenu user={user} role={activeSchool?.role ?? null} />
          </header>
          <div id="main" tabIndex={-1} className="flex min-w-0 flex-1 flex-col outline-none">
            {children}
          </div>
        </SidebarInset>
      </SidebarProvider>
    </SchoolProvider>
  )
}
