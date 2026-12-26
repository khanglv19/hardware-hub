"use client";

import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { SalesChart } from "@/components/sales-chart";
import { Badge, ErrorNote, PageHeader, Panel } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, dateTime, money, monthStart, todayIso } from "@/lib/format";
import { useCan } from "@/lib/session";
import { shiftFlags } from "@/lib/shift-flags";
import type { Dashboard, SalesReport, ShiftReview } from "@/lib/types";

function Figure({ label, value, note, href }: { label: string; value: string; note?: React.ReactNode; href: string }) {
  return (
    <Link href={href} className="block border-b border-line py-3 first:pt-0 last:border-0 last:pb-0 hover:text-steel">
      <span className="flex items-baseline justify-between gap-4">
        <span className="text-sm text-muted">{label}</span>
        <span className="font-semibold tabular-nums">{value}</span>
      </span>
      {note && <span className="mt-0.5 block text-right text-sm text-muted">{note}</span>}
    </Link>
  );
}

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

  return (
    <>
      <PageHeader title="Tổng quan" />
      <ErrorNote error={dashboard.error ?? sales.error} />
      {d && (
        <div className="grid gap-4 xl:grid-cols-[1fr_20rem]">
          <Panel>
            <p className="text-sm text-muted">Doanh thu hôm nay</p>
            <p className="narrow text-5xl font-semibold sm:text-6xl">{money(d.todayRevenue)}</p>
            <p className="mt-2 text-sm text-muted">
              {d.todayInvoices} hóa đơn{d.includesCost && <>, lãi gộp {money(d.todayGrossProfit)}</>}
            </p>
            {d.monthMissingCost > 0 && (
              <p className="mt-1 text-sm">
                <Link href="/sales/" className="text-oxide underline-offset-4 hover:underline">
                  {d.monthMissingCost} mặt hàng bán trong tháng chưa có giá vốn, nên lãi gộp đang cao hơn thực tế
                </Link>
              </p>
            )}
            <div className="mt-8 mb-4 flex flex-wrap items-baseline justify-between gap-2">
              <h2 className="narrow text-lg font-semibold">Doanh thu từng ngày trong tháng này</h2>
              <p className="text-sm text-muted">
                Cả tháng {money(d.monthRevenue)}
                {d.includesCost && <>, lãi gộp {money(d.monthGrossProfit)}</>}
              </p>
            </div>
            {sales.data && <SalesChart days={sales.data.days} {...month} showProfit={d.includesCost} />}
          </Panel>
          <div className="space-y-4">
            <Panel title="Công nợ và kho">
              <Figure label="Khách đang nợ" value={money(d.receivables)} href="/aging/" note={d.overdueReceivables > 0 ? <span className="text-oxide">Quá hạn {money(d.overdueReceivables)}</span> : "Không có nợ quá hạn"} />
              <Figure label="Nợ nhà cung cấp" value={money(d.payables)} href="/aging/?party=Supplier" />
              <Figure label="Hàng sắp hết" value={`${d.lowStockCount} mặt hàng`} href="/stock/?low=1" note={d.negativeStockCount > 0 && <span className="text-oxide">{d.negativeStockCount} mặt hàng tồn âm, cần nhập bù</span>} />
              {d.includesCost && <Figure label="Giá trị tồn kho" value={money(d.stockValue)} href="/stock/" />}
            </Panel>
            {can("ViewAuditLog") && shifts.data && (
              <Panel title="Ca cần xem lại" action={<Link href="/shifts/" className="text-sm font-medium text-steel underline-offset-4 hover:underline">Xem các ca</Link>}>
                {flagged.length === 0 && <p className="text-sm text-muted">7 ngày qua không có ca nào bất thường.</p>}
                <ul className="divide-y divide-line">
                  {flagged.slice(0, 4).map((s) => (
                    <li key={s.shiftId} className="py-2 text-sm first:pt-0 last:pb-0">
                      <p>
                        <span className="font-medium">{s.cashierName}</span>, mở ca {dateTime(s.openedAt)}
                      </p>
                      <p className="mt-1 flex flex-wrap gap-1">
                        {shiftFlags(s).map((f) => (
                          <Badge key={f} kind="warning">
                            {f}
                          </Badge>
                        ))}
                      </p>
                    </li>
                  ))}
                </ul>
              </Panel>
            )}
          </div>
        </div>
      )}
      {!d && !dashboard.error && <p className="text-muted">Đang tải…</p>}
    </>
  );
}
