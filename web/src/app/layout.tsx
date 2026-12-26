import "@fontsource-variable/archivo/wdth.css";
import "./globals.css";

import type { Metadata, Viewport } from "next";
import { Providers } from "@/components/providers";

export const metadata: Metadata = {
  title: { default: "HardwareHub", template: "%s | HardwareHub" },
  description: "Web quản trị cửa hàng HardwareHub",
  robots: { index: false, follow: false },
};

export const viewport: Viewport = { themeColor: "#16323f" };

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="vi">
      <body className="min-h-dvh antialiased">
        <Providers>{children}</Providers>
      </body>
    </html>
  );
}
