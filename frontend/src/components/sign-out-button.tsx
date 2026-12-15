"use client"

import { useRouter } from "next/navigation"
import { useState } from "react"
import { Button } from "@/components/ui/button"
import { createSupabaseBrowserClient } from "@/lib/supabase/client"
import { messages } from "@/messages/pt-BR"

export function SignOutButton() {
  const router = useRouter()
  const [pending, setPending] = useState(false)

  async function signOut() {
    setPending(true)
    await createSupabaseBrowserClient().auth.signOut()
    router.replace("/login")
    router.refresh()
  }

  return (
    <Button
      variant="outline"
      className="h-11 px-4"
      onClick={signOut}
      disabled={pending}
    >
      {messages.session.signOut}
    </Button>
  )
}
