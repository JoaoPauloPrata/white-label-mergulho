import type { Metadata, Viewport } from "next"
import { format, messages } from "@/messages/pt-BR"
import "./globals.css"

// Title and icons come from the tenant branding once it exists (task 011, generateMetadata).
export const metadata: Metadata = {
  title: format(messages.home.title, {
    productName: messages.product.defaultName,
  }),
}

export const viewport: Viewport = {
  width: "device-width",
  initialScale: 1,
}

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html lang="pt-BR" className="h-full antialiased">
      <body className="flex min-h-full flex-col">{children}</body>
    </html>
  )
}
