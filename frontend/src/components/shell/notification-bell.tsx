"use client"

import { Bell } from "lucide-react"
import { useRouter } from "next/navigation"
import { useCallback, useEffect, useState } from "react"
import { useText } from "@/components/branding-provider"
import { Button } from "@/components/ui/button"
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu"
import { LoadingState } from "@/components/ui/spinner"
import { createBrowserApiClient } from "@/lib/api/browser"
import { cn } from "@/lib/utils"
import { notificationMessages, type NotificationType } from "@/messages/notifications.pt-BR"

type Notification = {
  id: string
  type: NotificationType
  data: Record<string, string>
  isRead: boolean
  createdAt: string
}

const POLL_MS = 30_000
const timeFormat = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" })

/** Where a notification leads, from the ids it carries. */
function hrefOf(n: Notification): string | null {
  if (n.data.evaluationId) return `/evaluations/${n.data.evaluationId}`
  if (n.data.studentId) return `/students/${n.data.studentId}`
  if (n.type === "memberJoined") return "/team"
  if (n.data.postId) return "/wall"
  return null
}

/**
 * Bell of the top bar (task 110). New notifications show up without reloading: the count is read every 30 seconds
 * and whenever the tab gets the focus back (decision: polling instead of a socket, see docs/revisao-execucao-autonoma.md).
 */
export function NotificationBell() {
  const t = useText()
  const router = useRouter()
  const [count, setCount] = useState(0)
  const [items, setItems] = useState<Notification[]>([])
  const [loadingItems, setLoadingItems] = useState(false)

  const refreshCount = useCallback(async () => {
    const result = await createBrowserApiClient().get<number>("/api/notifications/unread-count")
    if (result.ok) setCount(result.data)
  }, [])

  useEffect(() => {
    const first = setTimeout(refreshCount, 0)
    const timer = setInterval(refreshCount, POLL_MS)
    const onFocus = () => void refreshCount()
    window.addEventListener("focus", onFocus)
    return () => {
      clearTimeout(first)
      clearInterval(timer)
      window.removeEventListener("focus", onFocus)
    }
  }, [refreshCount])

  async function open(isOpen: boolean) {
    if (!isOpen) return
    setLoadingItems(true)
    const result = await createBrowserApiClient().get<Notification[]>("/api/notifications?limit=20")
    setLoadingItems(false)
    if (result.ok) setItems(result.data)
  }

  async function select(n: Notification) {
    if (!n.isRead) {
      await createBrowserApiClient().post(`/api/notifications/${n.id}/read`)
      void refreshCount()
    }
    const href = hrefOf(n)
    if (href) router.push(href)
  }

  async function readAll() {
    await createBrowserApiClient().post("/api/notifications/read-all")
    setItems((all) => all.map((n) => ({ ...n, isRead: true })))
    setCount(0)
  }

  const label = count > 0
    ? `${notificationMessages.bell}, ${t(notificationMessages.unread, { count: String(count) })}`
    : notificationMessages.bell

  return (
    <DropdownMenu onOpenChange={open}>
      <DropdownMenuTrigger render={<Button variant="ghost" size="icon" className="relative size-11" aria-label={label} />}>
        <Bell aria-hidden className="size-5" />
        {count > 0 && (
          <span aria-hidden className="absolute top-1.5 right-1.5 flex min-w-4 items-center justify-center rounded-full bg-destructive px-1 text-[10px] leading-4 font-semibold text-white">
            {count > 99 ? "99+" : count}
          </span>
        )}
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="w-[min(22rem,calc(100vw-24px))]">
        <DropdownMenuLabel className="flex items-center justify-between gap-2">
          <span>{notificationMessages.bell}</span>
          {count > 0 && (
            <button className="min-h-11 text-xs font-normal underline underline-offset-4" onClick={readAll}>
              {notificationMessages.markAll}
            </button>
          )}
        </DropdownMenuLabel>
        <DropdownMenuSeparator />
        {loadingItems && items.length === 0 && <LoadingState className="min-h-20" />}
        {!loadingItems && items.length === 0 && <p className="p-3 text-sm text-muted-foreground">{notificationMessages.empty}</p>}
        {items.map((n) => (
          <DropdownMenuItem key={n.id} onClick={() => select(n)} className="flex min-h-11 flex-col items-start gap-0.5">
            <span className={cn("text-sm", !n.isRead && "font-semibold")}>
              {t(notificationMessages.types[n.type] ?? n.type, n.data)}
            </span>
            <span className="text-xs text-muted-foreground">{timeFormat.format(new Date(n.createdAt))}</span>
          </DropdownMenuItem>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  )
}
