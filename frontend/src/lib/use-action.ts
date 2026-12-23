"use client"

import { useRouter } from "next/navigation"
import { useState } from "react"
import { toast } from "sonner"
import type { ApiResult } from "@/lib/api/client"

/**
 * Runs a write call to the API with the standard feedback of task 026: a toast on success or failure, the
 * field errors kept for the form, and a router refresh so Server Components reload the data.
 * `key` names the call so `isPending(key)` tells which of several buttons sharing the action shows the spinner.
 */
export function useAction() {
  const router = useRouter()
  const [pending, setPending] = useState(false)
  const [pendingKey, setPendingKey] = useState<string | null>(null)
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({})
  const [error, setError] = useState<string | null>(null)

  async function run<T>(call: () => Promise<ApiResult<T>>, success?: string, key?: string): Promise<T | undefined> {
    setPending(true)
    setPendingKey(key ?? null)
    setError(null)
    setFieldErrors({})
    const result = await call()
    setPending(false)
    setPendingKey(null)

    if (!result.ok) {
      setFieldErrors(Object.fromEntries(Object.entries(result.error.fieldErrors).map(([k, v]) => [k, v[0] ?? ""])))
      setError(result.error.title)
      toast.error(result.error.title)
      return undefined
    }

    if (success) toast.success(success)
    router.refresh()
    return result.data
  }

  const isPending = (key: string) => pending && pendingKey === key

  return { run, pending, isPending, error, fieldErrors }
}
