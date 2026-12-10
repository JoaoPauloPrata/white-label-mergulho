import type { NextConfig } from "next"

const nextConfig: NextConfig = {
  cacheComponents: true,
  partialPrefetching: true,
  // The browser calls the API on the client's own host. Next.js proxies /api/* to the .NET API and
  // sends the original host in X-Forwarded-Host, which the API uses to resolve the tenant.
  async rewrites() {
    const apiBaseUrl = process.env.API_BASE_URL
    if (!apiBaseUrl) return []
    return [
      {
        source: "/api/:path*",
        destination: `${apiBaseUrl.replace(/\/+$/, "")}/api/:path*`,
      },
    ]
  },
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
}

export default nextConfig
