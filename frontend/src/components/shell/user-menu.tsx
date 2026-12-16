"use client"

import { CircleUser, LogOut, UserRound } from "lucide-react"
import Link from "next/link"
import { useRouter } from "next/navigation"
import { useText } from "@/components/branding-provider"
import { Button } from "@/components/ui/button"
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu"
import type { Role } from "@/lib/access"
import { createSupabaseBrowserClient } from "@/lib/supabase/client"
import type { CurrentUser } from "@/lib/user"
import { accessMessages } from "@/messages/access.pt-BR"
import { messages } from "@/messages/pt-BR"

export function UserMenu({ user, role }: { user: CurrentUser; role: Role | null }) {
  const t = useText()
  const router = useRouter()

  async function signOut() {
    await createSupabaseBrowserClient().auth.signOut()
    router.replace("/login")
    router.refresh()
  }

  return (
    <DropdownMenu>
      <DropdownMenuTrigger
        render={
          <Button variant="ghost" size="icon" className="size-11" aria-label={messages.shell.userMenu} />
        }
      >
        <CircleUser aria-hidden className="size-5" />
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="w-64">
        <DropdownMenuGroup>
          <DropdownMenuLabel className="flex flex-col gap-0.5">
            <span className="truncate text-sm font-medium text-foreground">{user.email}</span>
            {role && (
              <span className="text-xs font-normal text-muted-foreground">
                {t(messages.shell.roles[role])}
              </span>
            )}
          </DropdownMenuLabel>
        </DropdownMenuGroup>
        <DropdownMenuSeparator />
        <DropdownMenuItem render={<Link href="/account" />} className="min-h-11">
          <UserRound aria-hidden />
          {accessMessages.account.title}
        </DropdownMenuItem>
        <DropdownMenuItem onClick={signOut} className="min-h-11">
          <LogOut aria-hidden />
          {messages.session.signOut}
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  )
}
