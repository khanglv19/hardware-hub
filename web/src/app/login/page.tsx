import type { Metadata } from "next";
import { Suspense } from "react";
import { LoginForm } from "./login-form";

export const metadata: Metadata = { title: "Đăng nhập" };

export default function LoginPage() {
  return (
    <main className="grid min-h-dvh lg:grid-cols-[1fr_28rem]">
      <div className="flex flex-col justify-between bg-steel-deep text-white">
        <div className="px-8 py-10 lg:px-14 lg:py-16">
          <p className="narrow text-4xl font-semibold lg:text-6xl">HardwareHub</p>
          <p className="mt-4 max-w-sm text-white/80">Quản trị cửa hàng vật tư điện nước và kim khí: báo cáo, giá bán, khuyến mãi, công nợ khách và nhật ký tại quầy.</p>
        </div>
        <div className="ruler h-6 lg:h-14" aria-hidden />
      </div>
      <div className="flex items-center bg-white px-8 py-10">
        <Suspense>
          <LoginForm />
        </Suspense>
      </div>
    </main>
  );
}
