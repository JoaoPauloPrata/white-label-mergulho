"use client"

import {
  Award,
  Building2,
  CalendarDays,
  ClipboardCheck,
  FileBarChart,
  Contact,
  HeartHandshake,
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
  "heart-handshake": HeartHandshake,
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
export function AppShell({
  user,
  mine,
  activeSchool,
  children,
}: {
  user: CurrentUser
  mine: MySchools
  activeSchool: MySchool | null
  children: React.ReactNode
}) {
  const t = useText()
  const branding = useBranding()
  const pathname = usePathname()
  const isAdmin = mine.isTenantAdmin || mine.isPlatformAdmin

  const visible = (item: NavItem) =>
    AVAILABLE_HREFS.has(item.href) &&
    (item.platformOnly ? mine.isPlatformAdmin : item.adminOnly
      ? isAdmin
      : !!activeSchool && (!item.permission || activeSchool.permissions.includes(item.permission)))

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
          <SidebarHeader>
            <Link href="/" className="flex h-12 min-w-0 items-center gap-2 rounded-md px-2">
              {branding.assets.logo ? (
                // Same-origin asset served by the API; the alt is the product name.
                // eslint-disable-next-line @next/next/no-img-element
                <img
                  src={branding.assets.logo}
                  alt={branding.productName}
                  className="h-8 w-auto max-w-full object-contain"
                />
              ) : (
                <span className="truncate font-heading text-base font-semibold">
                  {branding.productName}
                </span>
              )}
            </Link>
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
        </Sidebar>
        <SidebarInset>
          <header className="sticky top-0 z-10 flex h-14 items-center gap-2 border-b bg-background px-2 sm:px-4">
            <SidebarTrigger className="size-11" aria-label={messages.shell.openMenu} />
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
