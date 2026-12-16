"use client"

import { createSupabaseBrowserClient } from "@/lib/supabase/client"

/**
 * Downloads a file from an authenticated API endpoint (the session token cannot go in a plain link) and opens it
 * in a new tab. Returns false when the API refused.
 */
export async function openAuthenticatedFile(path: string, schoolId?: string): Promise<boolean> {
  const token = (await createSupabaseBrowserClient().auth.getSession()).data.session?.access_token
  const response = await fetch(path, {
    headers: { ...(token ? { Authorization: `Bearer ${token}` } : {}), ...(schoolId ? { "X-School-Id": schoolId } : {}) },
  }).catch(() => null)
  if (!response?.ok) return false
  const url = URL.createObjectURL(await response.blob())
  window.open(url, "_blank", "noopener")
  setTimeout(() => URL.revokeObjectURL(url), 60_000)
  return true
}
