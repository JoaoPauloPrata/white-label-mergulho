"use client"

import { useRouter } from "next/navigation"
import { useState } from "react"
import { toast } from "sonner"
import type { ApiResult } from "@/lib/api/client"

/**
 * Runs a write call to the API with the standard feedback of task 026: a toast on success or failure, the
 * field errors kept for the form, and a router refresh so Server Components reload the data.
 */
export function useAction() {
  const router = useRouter()
  const [pending, setPending] = useState(false)
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({})
  const [error, setError] = useState<string | null>(null)

  async function run<T>(call: () => Promise<ApiResult<T>>, success?: string): Promise<T | undefined> {
    setPending(true)
    setError(null)
    setFieldErrors({})
    const result = await call()
    setPending(false)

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

  return { run, pending, error, fieldErrors }
}
