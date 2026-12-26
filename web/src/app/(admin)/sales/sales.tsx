"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { DateRange } from "@/components/date-range";
import { ProductSalesTable, SalesDaysTable } from "@/components/report-tables";
import { SalesChart } from "@/components/sales-chart";
import { PageHeader, Panel } from "@/components/ui";
import { api } from "@/lib/api";
import { money, monthStart, percent, quantity, todayIso } from "@/lib/format";
import type { SalesReport } from "@/lib/types";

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
          <SalesDaysTable days={r?.days} showProfit={r?.includesCost ?? false} error={report.error} busy={report.isPlaceholderData} />
        </Panel>
        <Panel title="Theo mặt hàng, bán chạy nhất trước">
          <ProductSalesTable products={r?.products.slice(0, 200)} showProfit={r?.includesCost ?? false} error={report.error} busy={report.isPlaceholderData} />
        </Panel>
      </div>
    </>
  );
}
