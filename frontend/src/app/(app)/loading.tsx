import { LoadingState } from "@/components/ui/spinner"

/** Shown inside the app frame while the next page's data loads. */
export default function Loading() {
  return <LoadingState className="min-h-80" />
}
