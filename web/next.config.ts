import type { NextConfig } from "next";

const apiUrl = process.env.HARDWAREHUB_API_URL ?? "http://127.0.0.1:5180";

const nextConfig: NextConfig = {
  trailingSlash: true,
  turbopack: {
    rules: {
      "*.css": { loaders: ["@tailwindcss/turbopack"], as: "*.css" },
    },
  },
  // Bản chạy thật là trang tĩnh do API (hoặc Cloudflare) phục vụ nên cùng địa chỉ với /api.
  // Lúc phát triển, máy chủ của Next.js chuyển tiếp /api sang API đang chạy trên máy.
  ...(process.env.NODE_ENV === "production"
    ? { output: "export" as const }
    : {
        skipTrailingSlashRedirect: true,
        rewrites: async () => [{ source: "/api/:path*", destination: `${apiUrl}/api/:path*` }],
      }),
};

export default nextConfig;
