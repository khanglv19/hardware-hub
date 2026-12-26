"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { KeyRound, LogOut, Menu, X } from "lucide-react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { Suspense, useEffect, useState } from "react";
import { api } from "@/lib/api";
import { SESSION_KEY, useCan, useSession } from "@/lib/session";
import { confirmLeave } from "@/lib/unsaved";
import { CopyHint } from "./copy-hint";
import { NAV, NAV_ITEMS } from "./nav";
import { Button, ErrorNote } from "./ui";

const itemClass = (active: boolean) =>
  `flex min-h-10 lg:min-h-9 lg:short:min-h-8 items-center gap-3 border-l-4 px-4 text-sm ${active ? "border-tape bg-white/10 font-medium text-white" : "border-transparent text-white/80 hover:bg-white/5 hover:text-white"}`;

/** Trang chi tiết như /products/edit/ vẫn sáng mục cha trong menu. */
const isActive = (href: string, path: string) => (href === "/" ? path === "/" : path.startsWith(href));

/** Khung của mọi trang sau đăng nhập: chưa đăng nhập thì về màn đăng nhập, menu chỉ hiện việc được phép. */
export function Shell({ children }: { children: React.ReactNode }) {
  const router = useRouter();
  const path = usePathname();
  const queries = useQueryClient();
  const session = useSession();
  const can = useCan();
  const [menuOpen, setMenuOpen] = useState(false);
  const user = session.data;

  useEffect(() => {
    if (user === null) router.replace(`/login/?next=${encodeURIComponent(path)}`);
  }, [user, path, router]);

  const allowed = NAV_ITEMS.filter((i) => can(i.permission));
  const current = NAV_ITEMS.find((i) => isActive(i.href, path));
  const home = allowed[0]?.href;
  // Người không xem báo cáo thì trang đầu là mục đầu tiên họ được dùng
  const redirect = path === "/" && user && home && home !== "/" ? home : null;
  useEffect(() => {
    if (redirect) router.replace(redirect);
  }, [redirect, router]);

  // Màn hình thấp thì menu phải cuộn: mục đang mở luôn nằm trong tầm nhìn
  const signedIn = Boolean(user);
  useEffect(() => {
    if (signedIn) document.querySelector("#menu [aria-current=page]")?.scrollIntoView({ block: "nearest" });
  }, [path, signedIn]);

  const signOut = useMutation({
    mutationFn: () => api.delete("session"),
    onSettled: () => {
      queries.clear();
      queries.setQueryData(SESSION_KEY, null);
    },
  });

  if (session.error) {
    return (
      <main className="mx-auto max-w-md space-y-4 px-6 py-24">
        <ErrorNote error={session.error} />
        <CopyHint error={session.error} />
        <Button kind="secondary" onClick={() => session.refetch()}>Thử lại</Button>
      </main>
    );
  }
  if (!user || redirect) return <p className="px-6 py-24 text-center text-muted">Đang mở…</p>;

  const onNavigate = (event: React.MouseEvent) => {
    if (!confirmLeave()) event.preventDefault();
    else setMenuOpen(false);
  };

  return (
    <div className="lg:grid lg:grid-cols-[15rem_1fr]">
      <a href="#content" className="sr-only focus:not-sr-only focus:absolute focus:z-50 focus:bg-white focus:p-3">
        Tới nội dung chính
      </a>
      <div className="sticky top-0 z-30 bg-steel-deep text-white lg:flex lg:h-dvh lg:flex-col">
        <div className="ruler h-2" aria-hidden />
        <div className="flex items-center justify-between px-4 py-3">
          <Link href="/" onClick={onNavigate} className="narrow text-xl font-semibold">
            HardwareHub
          </Link>
          <button type="button" className="grid size-10 place-items-center rounded lg:hidden" aria-expanded={menuOpen} aria-controls="menu" aria-label={menuOpen ? "Đóng menu" : "Mở menu"} onClick={() => setMenuOpen(!menuOpen)}>
            {menuOpen ? <X aria-hidden /> : <Menu aria-hidden />}
          </button>
        </div>
        <div id="menu" className={`${menuOpen ? "block" : "hidden"} max-h-[calc(100dvh-4.5rem)] overflow-y-auto pb-4 lg:flex lg:max-h-none lg:min-h-0 lg:flex-1 lg:flex-col lg:overflow-hidden lg:pb-2`}>
          <nav aria-label="Menu chính" className="lg:min-h-0 lg:flex-1 lg:overflow-y-auto">
            {NAV.map((group) => {
              const items = group.items.filter((i) => can(i.permission));
              if (items.length === 0) return null;
              return (
                <div key={group.title} className="mb-3 lg:short:mb-1">
                  <h2 className="px-5 py-1 text-xs lg:short:py-0.5 text-white/60">{group.title}</h2>
                  {items.map((item) => (
                    <Link key={item.href} href={item.href} onClick={onNavigate} aria-current={isActive(item.href, path) ? "page" : undefined} className={itemClass(isActive(item.href, path))}>
                      <item.icon aria-hidden className="size-4 shrink-0" />
                      {item.label}
                    </Link>
                  ))}
                </div>
              );
            })}
          </nav>
          <div className="border-t border-white/15 pt-3 lg:shrink-0">
            <p className="px-5 pb-1 text-sm">{user.displayName}</p>
            <Link href="/account/" onClick={onNavigate} className={itemClass(path === "/account/")}>
              <KeyRound aria-hidden className="size-4" />
              Đổi mật khẩu
            </Link>
            <button type="button" className={`${itemClass(false)} w-full`} disabled={signOut.isPending} onClick={() => confirmLeave() && signOut.mutate()}>
              <LogOut aria-hidden className="size-4" />
              Đăng xuất
            </button>
          </div>
        </div>
      </div>
      <main id="content" className="min-w-0 px-4 py-6 sm:px-8 lg:py-8">
        <div className="mx-auto max-w-6xl">
          {allowed.length === 0 && path === "/" ? (
            <p className="py-12 text-muted">Tài khoản này chưa được cấp màn hình nào trên web. Hãy nhờ quản trị cấp quyền, hoặc dùng app tính tiền tại quầy.</p>
          ) : current && !can(current.permission) ? (
            <p className="py-12 text-muted">Tài khoản của bạn chưa được cấp quyền xem trang này.</p>
          ) : (
            <Suspense>{children}</Suspense>
          )}
        </div>
      </main>
    </div>
  );
}
