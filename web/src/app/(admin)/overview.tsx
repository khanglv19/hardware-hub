"use client";

import { useQuery } from "@tanstack/react-query";
import { CalendarClock, ChevronRight, CircleCheck, type LucideIcon, PackageMinus, PackagePlus, PackageX, ShieldAlert, Tags } from "lucide-react";
import Link from "next/link";
import { SalesChart } from "@/components/sales-chart";
import { buttonClass, DetailRow, ErrorNote, PageHeader, Panel } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, date, money, monthStart, quantity, todayIso } from "@/lib/format";
import { useCan } from "@/lib/session";
import { shiftFlags } from "@/lib/shift-flags";
import type { Dashboard, SalesReport, ShiftReview } from "@/lib/types";

const textLink = "text-sm font-medium text-steel underline-offset-4 hover:underline";

/** Một việc chủ cửa hàng nên xem. Bấm cả dòng để tới đúng trang xử lý. */
function Todo({ icon: Icon, title, detail, href, urgent }: { icon: LucideIcon; title: string; detail: string; href: string; urgent?: boolean }) {
  return (
    <li>
      <Link href={href} className="flex items-center gap-3 rounded-xl px-2 py-2.5 hover:bg-steel-wash">
        <span className={`grid size-9 shrink-0 place-items-center rounded-xl ${urgent ? "bg-oxide-wash text-oxide" : "bg-tape-wash text-[#6b4e00]"}`}>
          <Icon aria-hidden className="size-4.5" />
        </span>
        <span className="min-w-0 flex-1 text-sm">
          <span className="block font-medium">{title}</span>
          <span className="block text-muted">{detail}</span>
        </span>
        <ChevronRight aria-hidden className="size-4 shrink-0 text-muted" />
      </Link>
    </li>
  );
}

/** Màn hình rộng là hai cột; màn hình hẹp thì các tấm xếp lại theo thứ tự cần xem trước. */
const column = "contents xl:block xl:min-w-0 xl:space-y-4";

export function Overview() {
  const can = useCan();
  const today = todayIso();
  const month = { from: monthStart(today), to: today };
  const dashboard = useQuery({ queryKey: ["reports", "dashboard"], queryFn: () => api.get<Dashboard>("reports/dashboard"), refetchInterval: 60_000 });
  const sales = useQuery({ queryKey: ["reports", "sales", month], queryFn: () => api.get<SalesReport>("reports/sales", month) });
  const week = { from: addDays(today, -6), to: today };
  const shifts = useQuery({ queryKey: ["shift-reviews", week], queryFn: () => api.get<ShiftReview[]>("shift-reviews", week), enabled: can("ViewAuditLog") });
  const flagged = shifts.data?.filter((s) => s.flags !== "None") ?? [];
  const d = dashboard.data;
  const earlier = sales.data?.days.filter((day) => day.date !== today && day.invoices > 0) ?? [];
  const average = earlier.length > 0 ? Math.round(earlier.reduce((n, day) => n + day.revenue, 0) / earlier.length / 1000) * 1000 : null;
  const best = sales.data?.products.slice(0, 5) ?? [];
  const quiet = d && d.overdueReceivables === 0 && d.negativeStockCount === 0 && d.lowStockCount === 0 && flagged.length === 0 && d.monthMissingCost === 0;

  return (
    <>
      <PageHeader title="Tổng quan">
        {can("ReceiveGoods") && (
          <Link href="/purchases/new/" className={buttonClass("secondary")}>
            <PackagePlus aria-hidden className="size-4" />
            Lập phiếu nhập
          </Link>
        )}
        {can("ChangePrices") && (
          <Link href="/bulk-prices/" className={buttonClass("secondary")}>
            <Tags aria-hidden className="size-4" />
            Đổi giá hàng loạt
          </Link>
        )}
      </PageHeader>
      <ErrorNote error={dashboard.error ?? sales.error} />
      {d && (
        <div className="grid grid-cols-1 items-start gap-4 xl:grid-cols-[1fr_21rem]">
          <div className={column}>
          <Panel className="order-1">
            <div className="flex flex-wrap items-end justify-between gap-x-8 gap-y-3">
              <div>
                <p className="text-sm text-muted">Doanh thu hôm nay</p>
                <p className="narrow text-5xl font-semibold sm:text-6xl">{money(d.todayRevenue)}</p>
              </div>
              <dl className="flex flex-wrap gap-x-7 gap-y-2 pb-1 text-sm">
                <div>
                  <dt className="text-muted">Hóa đơn</dt>
                  <dd className="text-base font-semibold">{quantity(d.todayInvoices)}</dd>
                </div>
                {d.includesCost && (
                  <div>
                    <dt className="text-muted">Lãi gộp</dt>
                    <dd className="text-base font-semibold">{money(d.todayGrossProfit)}</dd>
                  </div>
                )}
                {average !== null && (
                  <div>
                    <dt className="text-muted">Trung bình ngày có bán</dt>
                    <dd className="text-base font-semibold">{money(average)}</dd>
                  </div>
                )}
              </dl>
            </div>
            <div className="mt-7 mb-4 flex flex-wrap items-baseline justify-between gap-2">
              <h2 className="narrow text-lg font-semibold">Doanh thu từng ngày trong tháng này</h2>
              <p className="text-sm text-muted">
                Cả tháng {money(d.monthRevenue)}
                {d.includesCost && <>, lãi gộp {money(d.monthGrossProfit)}</>}
              </p>
            </div>
            {sales.data && <SalesChart days={sales.data.days} {...month} showProfit={d.includesCost} />}
          </Panel>
          <Panel className="order-3" title="Bán chạy trong tháng" action={<Link href="/sales/" className={textLink}>Xem doanh thu</Link>}>
            {best.length === 0 ? (
              <p className="text-sm text-muted">Tháng này chưa bán mặt hàng nào.</p>
            ) : (
              <ol className="space-y-2.5 text-sm">
                {best.map((p) => (
                  <li key={p.productId}>
                    <span className="flex justify-between gap-4">
                      <span className="min-w-0 truncate">{p.name}</span>
                      <span className="font-medium whitespace-nowrap tabular-nums">{money(p.revenue)}</span>
                    </span>
                    <span aria-hidden className="mt-1 block h-1.5 rounded-full bg-steel-wash">
                      <span className="block h-full rounded-full bg-bar" style={{ width: `${Math.max(2, (p.revenue / Math.max(1, best[0].revenue)) * 100)}%` }} />
                    </span>
                  </li>
                ))}
              </ol>
            )}
          </Panel>
          </div>
          <div className={column}>
          <Panel className="order-2" title="Cần để ý">
            {quiet ? (
              <p className="flex items-center gap-2 text-sm text-good">
                <CircleCheck aria-hidden className="size-4 shrink-0" />
                Không có nợ quá hạn, hàng sắp hết hay ca bất thường.
              </p>
            ) : (
              <ul className="-mx-2">
                {d.overdueReceivables > 0 && <Todo urgent icon={CalendarClock} title={`Khách nợ quá hạn ${money(d.overdueReceivables)}`} detail="Xem ai nợ và nợ từ bao giờ" href="/aging/" />}
                {d.negativeStockCount > 0 && <Todo urgent icon={PackageX} title={`${d.negativeStockCount} mặt hàng tồn âm`} detail="Bán khi chưa nhập, cần nhập bù" href="/stock/?low=1" />}
                {d.lowStockCount > 0 && <Todo icon={PackageMinus} title={`${d.lowStockCount} mặt hàng sắp hết`} detail="Tới mức tồn tối thiểu" href="/stock/?low=1" />}
                {d.monthMissingCost > 0 && <Todo icon={Tags} title={`${d.monthMissingCost} mặt hàng chưa có giá vốn`} detail="Lãi gộp đang cao hơn thực tế" href="/sales/" />}
                {flagged.slice(0, 3).map((s) => (
                  <Todo key={s.shiftId} icon={ShieldAlert} title={`Ca của ${s.cashierName} ngày ${date(s.openedAt).slice(0, 5)}`} detail={shiftFlags(s).join(", ")} href="/shifts/" />
                ))}
              </ul>
            )}
          </Panel>
          <Panel className="order-4" title="Công nợ và kho">
            <dl className="text-sm">
              <DetailRow label="Khách đang nợ">
                <Link href="/aging/" className={textLink}>{money(d.receivables)}</Link>
              </DetailRow>
              <DetailRow label="Nợ nhà cung cấp">
                <Link href="/aging/?party=Supplier" className={textLink}>{money(d.payables)}</Link>
              </DetailRow>
              {d.includesCost && (
                <DetailRow label="Giá trị tồn kho">
                  <Link href="/stock/" className={textLink}>{money(d.stockValue)}</Link>
                </DetailRow>
              )}
            </dl>
          </Panel>
          </div>
        </div>
      )}
      {!d && !dashboard.error && <p className="text-muted">Đang tải…</p>}
    </>
  );
}
