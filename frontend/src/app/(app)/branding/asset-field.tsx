"use client"

import { useRouter } from "next/navigation"
import { useRef, useState } from "react"
import { toast } from "sonner"
import { Button } from "@/components/ui/button"
import { createSupabaseBrowserClient } from "@/lib/supabase/client"
import { messages } from "@/messages/pt-BR"

type Asset = "logo" | "favicon" | "loginImage"

/** Upload, replace and remove one brand image. The API checks the real file type and size. */
export function AssetField({ asset, url }: { asset: Asset; url: string | null }) {
  const router = useRouter()
  const input = useRef<HTMLInputElement>(null)
  const [busy, setBusy] = useState<"PUT" | "DELETE" | null>(null)
  const label = messages.branding.assets[asset]

  async function send(method: "PUT" | "DELETE", file?: File) {
    setBusy(method)
    const token = (await createSupabaseBrowserClient().auth.getSession()).data.session?.access_token
    const body = file ? new FormData() : undefined
    if (file) body!.append("file", file)

    const response = await fetch(`/api/tenant/branding/assets/${asset}`, {
      method,
      body,
      headers: token ? { Authorization: `Bearer ${token}` } : {},
    }).catch(() => null)
    setBusy(null)

    if (!response?.ok) {
      const problem = await response?.json().catch(() => null)
      toast.error(problem?.title ?? messages.errors.unexpected)
      return
    }
    toast.success(file ? messages.branding.imageSaved : messages.branding.imageRemoved)
    router.refresh()
  }

  return (
    <div className="flex flex-col gap-2">
      <p className="text-sm font-medium">{label}</p>
      <div className="flex min-h-16 items-center justify-center rounded-md border bg-muted p-2">
        {url ? (
          // eslint-disable-next-line @next/next/no-img-element
          <img src={url} alt={label} className="max-h-24 max-w-full object-contain" />
        ) : (
          <span className="text-sm text-muted-foreground">{messages.branding.noImage}</span>
        )}
      </div>
      <input
        ref={input}
        type="file"
        accept={asset === "favicon" ? "image/png,image/jpeg,image/webp,image/x-icon" : "image/png,image/jpeg,image/webp"}
        className="sr-only"
        tabIndex={-1}
        aria-hidden
        onChange={(e) => {
          const file = e.target.files?.[0]
          e.target.value = ""
          if (file) void send("PUT", file)
        }}
      />
      <div className="flex flex-wrap gap-2">
        <Button type="button" variant="outline" className="h-11" loading={busy === "PUT"} disabled={busy !== null} onClick={() => input.current?.click()}>
          {busy === "PUT" ? messages.branding.uploading : url ? messages.branding.replace : messages.branding.upload}
          <span className="sr-only">: {label}</span>
        </Button>
        {url && (
          <Button type="button" variant="ghost" className="h-11" loading={busy === "DELETE"} disabled={busy !== null} onClick={() => void send("DELETE")}>
            {messages.branding.remove}
            <span className="sr-only">: {label}</span>
          </Button>
        )}
      </div>
    </div>
  )
}
