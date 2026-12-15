import { cn } from "@/lib/utils"

/**
 * Native select styled with the tokens: best keyboard, screen reader and mobile behavior for short option lists.
 * 16px text avoids the iOS zoom (guide 08 §9).
 */
export function NativeSelect({ className, ...props }: React.ComponentProps<"select">) {
  return (
    <select
      {...props}
      className={cn(
        "h-11 w-full min-w-0 rounded-md border border-input bg-background px-3 text-base focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none disabled:opacity-50",
        className,
      )}
    />
  )
}
