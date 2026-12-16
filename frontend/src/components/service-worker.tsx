"use client"

import { useEffect } from "react"

/** Registers the service worker of the installed app (task 015). Production only: in development it would fight HMR. */
export function ServiceWorker() {
  useEffect(() => {
    if (process.env.NODE_ENV !== "production" || !("serviceWorker" in navigator)) return
    navigator.serviceWorker.register("/sw.js", { scope: "/", updateViaCache: "none" }).catch(() => {
      // Installing is optional: the site works the same without the worker.
    })
  }, [])

  return null
}
