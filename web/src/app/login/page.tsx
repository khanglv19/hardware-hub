import type { Metadata } from "next";
import { Suspense } from "react";
import { LoginForm } from "./login-form";

export const metadata: Metadata = { title: "Đăng nhập" };

export default function LoginPage() {
  return (
    <main className="mx-auto grid min-h-dvh max-w-5xl content-center items-center gap-8 px-4 py-8 lg:grid-cols-[1fr_25rem] lg:gap-16">
      <div>
        <p className="narrow text-5xl font-semibold text-steel-deep lg:text-8xl">HardwareHub</p>
        <p className="mt-3 max-w-xs text-balance text-steel-deep lg:text-lg">Trang quản trị cửa hàng vật tư điện nước và kim khí.</p>
      </div>
      <div className="glass flex min-h-80 items-center rounded-3xl p-6 sm:p-8">
        <Suspense>
          <LoginForm />
        </Suspense>
      </div>
    </main>
  );
}
