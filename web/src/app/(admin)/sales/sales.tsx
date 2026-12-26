"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { SalesChart } from "@/components/sales-chart";
import { PageHeader, Panel } from "@/components/ui";
import { api } from "@/lib/api";
import { date, money, monthStart, percent, quantity, todayIso } from "@/lib/format";
import type { ProductSales, SalesDay, SalesReport } from "@/lib/types";

export function Sales() {
  const [range, setRange] = useState(() => ({ from: monthStart(todayIso()), to: todayIso() }));
  const report = useQuery({ queryKey: ["reports", "sales", range], queryFn: async () => ({ ...(await api.get<SalesReport>("reports/sales", range)), range }), placeholderData: keepPreviousData });
  const r = report.data;
  const missingCost = r?.products.filter((p) => p.missingCost).length ?? 0;
  const summary = r && [
    ["Doanh thu", money(r.revenue)],
    ["Số hóa đơn", quantity(r.days.reduce((n, d) => n + d.invoices, 0))],
    ...(r.includesCost ? [["Giá vốn", money(r.cost)], ["Lãi gộp", `${money(r.grossProfit)} (${percent(r.margin)})`]] : []),
    ["Chi vặt trong ca", money(r.cashExpenses)],
    ["Hóa đơn hủy", quantity(r.cancelledInvoices)],
  ];

  return (
    <>
      <PageHeader title="Doanh thu và lãi" description="Doanh thu đã trừ hàng khách trả trong ngày. Hóa đơn hủy không tính vào doanh thu." />
      <div className="mb-4">
        <DateRange value={range} onChange={setRange} />
      </div>
      <div className="space-y-4">
        <Panel className={report.isPlaceholderData ? "opacity-60" : ""}>
          {summary && (
            <dl className="mb-6 flex flex-wrap gap-x-8 gap-y-3">
              {summary.map(([label, value]) => (
                <div key={label}>
                  <dt className="text-sm text-muted">{label}</dt>
                  <dd className="text-lg font-semibold">{value}</dd>
                </div>
              ))}
            </dl>
          )}
          {missingCost > 0 && <p className="mb-4 text-sm text-oxide">{missingCost} mặt hàng được bán khi chưa có giá vốn (chưa nhập kho), nên lãi gộp ở đây cao hơn thực tế.</p>}
          {r && <SalesChart days={r.days} {...r.range} showProfit={r.includesCost} />}
        </Panel>
        <Panel title="Theo ngày">
          <DataTable<SalesDay>
            label="Doanh thu theo ngày"
            rows={r && [...r.days].reverse()}
            error={report.error}
            busy={report.isPlaceholderData}
            rowKey={(d) => d.date}
            empty="Không có hóa đơn nào trong khoảng ngày này."
            columns={[
              { header: "Ngày", cell: (d) => date(d.date) },
              { header: "Hóa đơn", right: true, hideBelow: "sm", cell: (d) => d.invoices },
              { header: "Doanh thu", right: true, cell: (d) => money(d.revenue) },
              ...(r?.includesCost ? [{ header: "Lãi gộp", right: true, cell: (d: SalesDay) => money(d.grossProfit) }] : []),
              { header: "Tiền mặt", right: true, hideBelow: "md", cell: (d) => money(d.cash) },
              { header: "Chuyển khoản, ví", right: true, hideBelow: "md", cell: (d) => money(d.transfer) },
              { header: "Ghi nợ", right: true, hideBelow: "md", cell: (d) => money(d.debt) },
              { header: "Khách trả hàng", right: true, hideBelow: "lg", cell: (d) => money(d.returns) },
            ]}
          />
        </Panel>
        <Panel title="Theo mặt hàng, bán chạy nhất trước">
          <DataTable<ProductSales>
            label="Doanh thu theo mặt hàng"
            rows={r?.products.slice(0, 200)}
            error={report.error}
            busy={report.isPlaceholderData}
            rowKey={(p) => p.productId}
            empty="Chưa bán mặt hàng nào trong khoảng ngày này."
            columns={[
              { header: "Mã", hideBelow: "sm", cell: (p) => p.code },
              { header: "Tên hàng", wrap: true, cell: (p) => p.name },
              { header: "Số lượng", right: true, cell: (p) => `${quantity(p.baseQuantity)} ${p.baseUnit}` },
              { header: "Doanh thu", right: true, cell: (p) => money(p.revenue) },
              ...(r?.includesCost ? [{ header: "Lãi gộp", right: true, hideBelow: "sm" as const, cell: (p: ProductSales) => <>{money(p.grossProfit)}{p.missingCost && <span className="block text-oxide">Chưa có giá vốn</span>}</> }] : []),
            ]}
          />
        </Panel>
      </div>
    </>
  );
}
