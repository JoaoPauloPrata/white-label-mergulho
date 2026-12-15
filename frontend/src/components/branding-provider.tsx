"use client"

import { createContext, useCallback, useContext } from "react"
import type { Branding, ModuleKey } from "@/lib/branding"
import { renderTerms } from "@/lib/vocabulary"

const BrandingContext = createContext<Branding | null>(null)

export function BrandingProvider({
  branding,
  children,
}: {
  branding: Branding
  children: React.ReactNode
}) {
  return <BrandingContext value={branding}>{children}</BrandingContext>
}

export function useBranding(): Branding {
  const branding = useContext(BrandingContext)
  if (!branding) throw new Error("useBranding must be used inside BrandingProvider.")
  return branding
}

/**
 * Renders catalog texts with the tenant vocabulary and product name, e.g.
 * `t("{g:classGroup|Novo|Nova} {term:classGroup}")` → "Nova turma" or "Novo grupo".
 */
export function useText(): (template: string, values?: Record<string, string>) => string {
  const branding = useBranding()
  return useCallback(
    (template, values = {}) =>
      renderTerms(template, branding.terms).replace(/\{(\w+)\}/g, (match, key: string) =>
        key === "productName" ? branding.productName : (values[key] ?? match),
      ),
    [branding],
  )
}

export function useModuleLabel(): (key: ModuleKey) => string {
  const branding = useBranding()
  return useCallback((key) => branding.moduleLabels[key], [branding])
}
