"use client"

import { useText } from "@/components/branding-provider"
import { Badge } from "@/components/ui/badge"
import { academicMessages } from "@/messages/academics.pt-BR"

/** Level tag (task 040). A student without level shows it explicitly, in gray. */
export function LevelBadge({ name }: { name: string | null }) {
  const t = useText()
  return name ? (
    <Badge variant="secondary">{name}</Badge>
  ) : (
    <Badge variant="outline" className="text-muted-foreground">
      {t(academicMessages.level.none)}
    </Badge>
  )
}
