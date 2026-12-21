import { Loader2Icon } from "lucide-react"
import { cn } from "cn"
import { messages } from "@/messages/pt-BR"

/** Spinning circle that signals work in progress; announced to screen readers unless decorative. */
function Spinner({
  className,
  decorative = false,
  ...props
}: React.ComponentProps<"svg"> & { decorative?: boolean }) {
  return (
    <Loader2Icon
      data-slot="spinner"
      role={decorative ? undefined : "status"}
      aria-label={decorative ? undefined : messages.loading.label}
      aria-hidden={decorative || undefined}
      className={cn("size-4 animate-spin motion-reduce:animate-[spin_1.5s_linear_infinite]", className)}
      {...props}
    />
  )
}

/** Centered spinner that holds the space of content still loading (Suspense fallbacks, route loading). */
function LoadingState({ className, label = messages.loading.label }: { className?: string; label?: string }) {
  return (
    <div
      role="status"
      aria-live="polite"
      className={cn("flex min-h-40 flex-col items-center justify-center gap-3 text-muted-foreground", className)}
    >
      <Spinner decorative className="size-8 text-primary" />
      <span className="text-sm">{label}</span>
    </div>
  )
}

export { Spinner, LoadingState }
