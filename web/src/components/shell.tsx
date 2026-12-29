"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { ChevronDown, KeyRound, LogOut, Menu, X } from "lucide-react";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { Suspense, useEffect, useState } from "react";
import { api } from "@/lib/api";
import { SESSION_KEY, useCan, useSession } from "@/lib/session";
import { confirmLeave } from "@/lib/unsaved";
import { CopyHint } from "./copy-hint";
import { HOME, NAV, NAV_ITEMS } from "./nav";
import { Button, ErrorNote } from "./ui";

const itemClass = (active: boolean) =>
  `flex min-h-10 items-center rounded-xl px-3 text-sm lg:min-h-8.5 ${active ? "bg-white/18 font-medium text-white shadow-[inset_0_1px_0_rgb(255_255_255/0.25)]" : "text-white/80 hover:bg-white/10 hover:text-white"}`;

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

  // Vào trang nào thì mở nhóm chứa trang đó; bấm nhóm khác thì nhóm đang mở gập lại
  const currentGroup = NAV.find((g) => g.items.some((i) => isActive(i.href, path)))?.title ?? null;
  const [group, setGroup] = useState({ path, open: currentGroup });
  if (group.path !== path) setGroup({ path, open: currentGroup });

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
    <div className="lg:grid lg:grid-cols-[16.25rem_1fr]">
      <a href="#content" className="sr-only focus:not-sr-only focus:absolute focus:z-50 focus:bg-white focus:p-3">
        Tới nội dung chính
      </a>
      <div className="glass-tinted sticky top-2 z-30 mx-2 rounded-2xl text-white lg:top-3 lg:mx-0 lg:ml-3 lg:flex lg:h-[calc(100dvh-1.5rem)] lg:flex-col">
        <div className="flex items-center justify-between px-4 py-2 lg:px-5 lg:pt-4 lg:pb-3">
          <Link href="/" onClick={onNavigate} className="narrow text-xl font-semibold lg:text-2xl">
            HardwareHub
          </Link>
          <button type="button" className="grid size-10 place-items-center rounded-xl lg:hidden" aria-expanded={menuOpen} aria-controls="menu" aria-label={menuOpen ? "Đóng menu" : "Mở menu"} onClick={() => setMenuOpen(!menuOpen)}>
            {menuOpen ? <X aria-hidden /> : <Menu aria-hidden />}
          </button>
        </div>
        <div id="menu" className={`${menuOpen ? "block" : "hidden"} max-h-[calc(100dvh-5rem)] overflow-y-auto px-2 pb-2 lg:flex lg:max-h-none lg:min-h-0 lg:flex-1 lg:flex-col lg:overflow-hidden`}>
          <nav aria-label="Menu chính" className="space-y-0.5 lg:min-h-0 lg:flex-1 lg:overflow-y-auto">
            {can(HOME.permission) && (
              <Link href={HOME.href} onClick={onNavigate} aria-current={path === "/" ? "page" : undefined} className={`${itemClass(path === "/")} gap-3 lg:min-h-10`}>
                <HOME.icon aria-hidden className={`size-4.5 shrink-0 ${path === "/" ? "text-tape" : ""}`} />
                {HOME.label}
              </Link>
            )}
            {NAV.map((g, index) => {
              const items = g.items.filter((i) => can(i.permission));
              if (items.length === 0) return null;
              const expanded = group.open === g.title;
              return (
                <div key={g.title}>
                  <button type="button" aria-expanded={expanded} aria-controls={`menu-${index}`} onClick={() => setGroup({ path, open: expanded ? null : g.title })} className={`${itemClass(false)} w-full gap-3 lg:min-h-10 ${currentGroup === g.title ? "font-medium text-white" : ""}`}>
                    <g.icon aria-hidden className={`size-4.5 shrink-0 ${currentGroup === g.title ? "text-tape" : ""}`} />
                    <span className="flex-1 text-left">{g.title}</span>
                    <ChevronDown aria-hidden className={`size-4 opacity-70 motion-safe:transition-transform ${expanded ? "rotate-180" : ""}`} />
                  </button>
                  <div id={`menu-${index}`} hidden={!expanded} className="mt-0.5 mb-1.5 ml-5 space-y-0.5 border-l border-white/20 pl-2.5">
                    {items.map((item) => (
                      <Link key={item.href} href={item.href} onClick={onNavigate} aria-current={isActive(item.href, path) ? "page" : undefined} className={itemClass(isActive(item.href, path))}>
                        {item.label}
                      </Link>
                    ))}
                  </div>
                </div>
              );
            })}
          </nav>
          <div className="mt-2 border-t border-white/20 pt-2 lg:shrink-0">
            <p className="px-3 pt-1 pb-0.5 text-sm font-medium">{user.displayName}</p>
            <Link href="/account/" onClick={onNavigate} className={`${itemClass(path === "/account/")} gap-3`}>
              <KeyRound aria-hidden className="size-4" />
              Đổi mật khẩu
            </Link>
            <button type="button" className={`${itemClass(false)} w-full gap-3`} disabled={signOut.isPending} onClick={() => confirmLeave() && signOut.mutate()}>
              <LogOut aria-hidden className="size-4" />
              Đăng xuất
            </button>
          </div>
        </div>
      </div>
      <main id="content" className="min-w-0 px-3 py-6 sm:px-6 lg:px-7">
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
