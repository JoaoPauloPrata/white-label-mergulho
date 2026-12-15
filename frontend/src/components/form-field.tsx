import { Label } from "@/components/ui/label"

/**
 * Label, control, help text and error of one form field. The control receives `id`, `aria-describedby` and
 * `aria-invalid` through `children(props)` so screen readers read help and error with it.
 */
export function FormField({
  id,
  label,
  help,
  error,
  children,
}: {
  id: string
  label: string
  help?: string
  error?: string
  children: (props: {
    id: string
    "aria-describedby"?: string
    "aria-invalid"?: boolean
  }) => React.ReactNode
}) {
  const describedBy = [help && `${id}-help`, error && `${id}-error`].filter(Boolean).join(" ") || undefined

  return (
    <div className="flex min-w-0 flex-col gap-2">
      <Label htmlFor={id}>{label}</Label>
      {children({ id, "aria-describedby": describedBy, "aria-invalid": error ? true : undefined })}
      {help && (
        <p id={`${id}-help`} className="text-sm text-muted-foreground">
          {help}
        </p>
      )}
      {error && (
        <p id={`${id}-error`} className="text-sm text-destructive">
          {error}
        </p>
      )}
    </div>
  )
}

/** First message of each field from an API validation error (camelCase field names). */
export function fieldErrors(errors: Record<string, string[]>): Record<string, string> {
  return Object.fromEntries(Object.entries(errors).map(([field, messages]) => [field, messages[0] ?? ""]))
}
