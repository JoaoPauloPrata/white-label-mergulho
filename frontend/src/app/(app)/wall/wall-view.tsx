"use client"

import { ChevronLeft, ChevronRight, Heart, ImagePlus, Trash2 } from "lucide-react"
import { useRouter } from "next/navigation"
import { useRef, useState, useTransition, type FormEvent } from "react"
import { toast } from "sonner"
import { useActiveSchool, useSchoolApi } from "@/components/shell/school-context"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Spinner } from "@/components/ui/spinner"
import { Textarea } from "@/components/ui/textarea"
import { createSupabaseBrowserClient } from "@/lib/supabase/client"
import { cn } from "@/lib/utils"
import { useAction } from "@/lib/use-action"

export type WallPost = {
  id: string
  authorId: string
  authorName: string
  content: string
  imageUrl: string | null
  createdAt: string
  likes: number
  likedByMe: boolean
  comments: { id: string; authorName: string; content: string; createdAt: string }[]
  canEdit: boolean
}

const text = {
  placeholder: "Escreva uma publicação para a equipe",
  addImage: "Adicionar imagem",
  removeImage: "Remover imagem",
  publish: "Publicar",
  publishing: "Publicando…",
  published: "Publicação feita.",
  like: "Curtir",
  unlike: "Descurtir",
  comment: "Comentar",
  commentLabel: "Escreva um comentário",
  delete: "Excluir publicação",
  deleted: "Publicação excluída.",
  empty: "Nenhuma publicação neste mês.",
  previous: "Mês anterior",
  next: "Próximo mês",
  imageAlt: "Imagem da publicação de {name}",
}

const dateTime = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" })
const monthName = new Intl.DateTimeFormat("pt-BR", { month: "long", year: "numeric", timeZone: "UTC" })

/** Shrinks the image in the browser (max 1600px, JPEG) before the upload. */
async function resize(file: File): Promise<Blob> {
  const bitmap = await createImageBitmap(file)
  const scale = Math.min(1, 1600 / Math.max(bitmap.width, bitmap.height))
  const canvas = document.createElement("canvas")
  canvas.width = Math.round(bitmap.width * scale)
  canvas.height = Math.round(bitmap.height * scale)
  canvas.getContext("2d")!.drawImage(bitmap, 0, 0, canvas.width, canvas.height)
  return await new Promise((resolve, reject) =>
    canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error("resize failed"))), "image/jpeg", 0.85))
}

function shiftMonth(month: string, delta: number): string {
  const [y, m] = month.split("-").map(Number)
  return new Date(Date.UTC(y, m - 1 + delta, 1)).toISOString().slice(0, 7)
}

export function WallView({ posts, month, canPublish }: { posts: WallPost[]; month: string; canPublish: boolean }) {
  const router = useRouter()
  const [navigating, startTransition] = useTransition()
  const goToMonth = (delta: number) => startTransition(() => router.push(`/wall?month=${shiftMonth(month, delta)}`))
  const [y, m] = month.split("-").map(Number)

  return (
    <div className="mx-auto flex w-full max-w-2xl min-w-0 flex-col gap-4">
      {canPublish && <Composer />}
      <nav className="flex items-center justify-between gap-2" aria-label="Meses">
        <Button variant="ghost" size="icon" className="size-11" aria-label={text.previous} disabled={navigating} onClick={() => goToMonth(-1)}>
          <ChevronLeft aria-hidden />
        </Button>
        <p className="flex items-center gap-2 font-medium capitalize">
          {monthName.format(new Date(Date.UTC(y, m - 1, 1)))}
          {navigating && <Spinner className="text-primary" />}
        </p>
        <Button variant="ghost" size="icon" className="size-11" aria-label={text.next} disabled={navigating} onClick={() => goToMonth(1)}>
          <ChevronRight aria-hidden />
        </Button>
      </nav>
      <ul className="flex flex-col gap-4">
        {posts.map((post) => <li key={post.id}><PostCard post={post} /></li>)}
        {posts.length === 0 && <li className="rounded-md border border-dashed p-6 text-center text-muted-foreground">{text.empty}</li>}
      </ul>
    </div>
  )
}

function Composer() {
  const router = useRouter()
  const school = useActiveSchool()
  const [content, setContent] = useState("")
  const [image, setImage] = useState<Blob | null>(null)
  const [busy, setBusy] = useState(false)
  const input = useRef<HTMLInputElement>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!content.trim()) return
    setBusy(true)
    const form = new FormData()
    form.append("content", content)
    if (image) form.append("image", image, "imagem.jpg")
    const token = (await createSupabaseBrowserClient().auth.getSession()).data.session?.access_token
    const response = await fetch("/api/wall", {
      method: "POST",
      body: form,
      headers: { ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(school ? { "X-School-Id": school.id } : {}) },
    }).catch(() => null)
    setBusy(false)
    if (!response?.ok) {
      const problem = await response?.json().catch(() => null)
      toast.error(problem?.title ?? "Não foi possível publicar.")
      return
    }
    setContent("")
    setImage(null)
    toast.success(text.published)
    router.refresh()
  }

  return (
    <Card>
      <CardContent>
        <form onSubmit={submit} className="flex flex-col gap-3">
          <Textarea aria-label={text.placeholder} placeholder={text.placeholder} value={content} maxLength={4000}
            onChange={(e) => setContent(e.target.value)} className="min-h-24 text-base" />
          {image && (
            <div className="flex items-center justify-between gap-2 rounded-md bg-muted p-2 text-sm">
              <span>{Math.round(image.size / 1024)} KB</span>
              <Button type="button" variant="ghost" className="h-11" onClick={() => setImage(null)}>{text.removeImage}</Button>
            </div>
          )}
          <input ref={input} type="file" accept="image/png,image/jpeg,image/webp" className="sr-only" tabIndex={-1} aria-hidden
            onChange={async (e) => {
              const file = e.target.files?.[0]
              e.target.value = ""
              if (file) setImage(await resize(file))
            }} />
          <div className="flex flex-wrap justify-between gap-2">
            <Button type="button" variant="outline" className="h-11" onClick={() => input.current?.click()}>
              <ImagePlus aria-hidden />
              {text.addImage}
            </Button>
            <Button type="submit" className="h-11 px-6" loading={busy} disabled={!content.trim()}>{busy ? text.publishing : text.publish}</Button>
          </div>
        </form>
      </CardContent>
    </Card>
  )
}

function PostCard({ post }: { post: WallPost }) {
  const api = useSchoolApi()
  const { run, pending, isPending } = useAction()
  const [comment, setComment] = useState("")

  async function send(event: FormEvent) {
    event.preventDefault()
    if (!comment.trim()) return
    if (await run(() => api.post(`/api/wall/${post.id}/comments`, { content: comment }), undefined, "comment") !== undefined) setComment("")
  }

  return (
    <Card>
      <CardContent className="flex flex-col gap-3">
        <header className="flex items-start justify-between gap-2">
          <div className="flex flex-col">
            <span className="font-medium">{post.authorName}</span>
            <span className="text-xs text-muted-foreground">{dateTime.format(new Date(post.createdAt))}</span>
          </div>
          {post.canEdit && (
            <Button variant="ghost" size="icon" className="size-11" aria-label={text.delete} loading={isPending("delete")} disabled={pending}
              onClick={() => run(() => api.delete(`/api/wall/${post.id}`), text.deleted, "delete")}>
              <Trash2 aria-hidden />
            </Button>
          )}
        </header>
        <p className="text-base whitespace-pre-wrap">{post.content}</p>
        {post.imageUrl && (
          // Temporary signed link served by the API (private storage).
          // eslint-disable-next-line @next/next/no-img-element
          <img src={post.imageUrl} alt={text.imageAlt.replace("{name}", post.authorName)} loading="lazy"
            className="max-h-[28rem] w-full rounded-md bg-muted object-contain" />
        )}
        <div className="flex items-center gap-2">
          <Button variant="ghost" className="h-11" aria-pressed={post.likedByMe} loading={isPending("like")} disabled={pending}
            onClick={() => run(() => api.post(`/api/wall/${post.id}/like`), undefined, "like")}>
            <Heart aria-hidden className={cn(post.likedByMe && "fill-current")} />
            <span className="tabular-nums">{post.likes}</span>
            <span className="sr-only">{post.likedByMe ? text.unlike : text.like}</span>
          </Button>
        </div>
        {post.comments.length > 0 && (
          <ul className="flex flex-col gap-2 border-t pt-2 text-sm">
            {post.comments.map((c) => (
              <li key={c.id}><span className="font-medium">{c.authorName}</span> {c.content}</li>
            ))}
          </ul>
        )}
        <form onSubmit={send} className="flex gap-2">
          <Input aria-label={text.commentLabel} placeholder={text.commentLabel} value={comment} maxLength={1000}
            onChange={(e) => setComment(e.target.value)} className="h-11 text-base" />
          <Button type="submit" variant="outline" className="h-11" loading={isPending("comment")} disabled={pending || !comment.trim()}>{text.comment}</Button>
        </form>
      </CardContent>
    </Card>
  )
}
