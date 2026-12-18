"use client"

import { useText } from "@/components/branding-provider"
import { Badge } from "@/components/ui/badge"
import { evaluationMessages } from "@/messages/evaluations.pt-BR"

export type EvaluationStatus = keyof typeof evaluationMessages.statuses

/** State colors are the product's (guide 08 §2): waiting is amber, done is green, rejected is red. */
const VARIANTS: Record<
  EvaluationStatus,
  "secondary" | "warning" | "info" | "success" | "destructive" | "outline"
> = {
  notEvaluated: "outline",
  draft: "secondary",
  submitted: "warning",
  approved: "info",
  rejected: "destructive",
  completed: "success",
}

export function EvaluationStatusBadge({
  status,
  className,
}: {
  status: EvaluationStatus
  className?: string
}) {
  const t = useText()
  return (
    <Badge variant={VARIANTS[status]} className={className}>
      {t(evaluationMessages.statuses[status])}
    </Badge>
  )
}
