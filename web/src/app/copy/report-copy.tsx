"use client";

import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { useState } from "react";
import { AgingTable, ProductSalesTable, SalesDaysTable, ShiftsTable, StockTable } from "@/components/report-tables";
import { SalesChart } from "@/components/sales-chart";
import { Segments } from "@/components/segments";
import { buttonClass, Checkbox, DetailRow, ErrorNote, Panel, SearchBox, SelectField } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, date, money, monthStart, time } from "@/lib/format";
import type { CopyManifest, CopyOverview, CopySalesMonth, DebtAging, ShiftReview, StockRow } from "@/lib/types";

const VIEWS = [
  { value: "overview", label: "Tổng quan" },
  { value: "sales", label: "Doanh thu" },
  { value: "stock", label: "Tồn kho" },
  { value: "debts", label: "Công nợ" },
  { value: "shifts", label: "Kết toán" },
] as const;

const SALES = "sales-";
const useCopy = <T,>(section: string, asOf: string) => useQuery({ queryKey: ["copy", section, asOf], queryFn: () => api.copy<T>(section), staleTime: Infinity });
const monthLabel = (month: string) => `Tháng ${Number(month.slice(5))}/${month.slice(0, 4)}`;

/** Ngày cuối để vẽ biểu đồ: tháng đang chạy thì dừng ở ngày có số liệu. */
function monthRange(month: string, asOf: string) {
  const from = `${month}-01`;
  const end = addDays(monthStart(addDays(from, 31)), -1);
  const last = asOf.slice(0, 10);
  return { from, to: end < last ? end : last };
}

/** Xem báo cáo khi máy cửa hàng tắt. Đọc từ bản sao trên cloud nên không cần đăng nhập HardwareHub, Cloudflare đã xác nhận email. */
export function ReportCopy() {
  const [view, setView] = useState<(typeof VIEWS)[number]["value"]>("overview");
  const manifest = useQuery({ queryKey: ["copy"], queryFn: () => api.copy<CopyManifest>(), refetchInterval: 5 * 60_000 });
  const m = manifest.data;

  return (
    <>
      <header className="bg-steel-deep text-white">
        <div className="ruler h-2" aria-hidden />
        <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-4 px-4 py-4 sm:px-8">
          <div>
            <h1 className="narrow text-2xl font-semibold">Bản sao báo cáo{m && `, ${m.storeName}`}</h1>
            {m && (
              <p className="text-white/80">
                Số liệu đến {time(m.asOf)} ngày {date(m.asOf)}. Chỉ để xem, không sửa được.
              </p>
            )}
          </div>
          <Link href="/" className={buttonClass("secondary")}>
            Vào bản đầy đủ
          </Link>
        </div>
      </header>
      <main className="mx-auto max-w-6xl px-4 py-6 sm:px-8">
        <ErrorNote error={manifest.error} />
        {!m && !manifest.error && <p className="text-muted">Đang mở…</p>}
        {m && (
          <>
            <Segments label="Xem phần nào" options={VIEWS} value={view} onChange={setView} />
            {view === "overview" && <Overview asOf={m.asOf} />}
            {view === "sales" && <Sales manifest={m} />}
            {view === "stock" && <Stock asOf={m.asOf} />}
            {view === "debts" && <Debts asOf={m.asOf} />}
            {view === "shifts" && <Shifts asOf={m.asOf} />}
          </>
        )}
      </main>
    </>
  );
}

function Overview({ asOf }: { asOf: string }) {
  const overview = useCopy<CopyOverview>("overview", asOf);
  if (!overview.data) return overview.error ? <ErrorNote error={overview.error} /> : <p className="text-muted">Đang tải…</p>;
  const { date: day, figures: f } = overview.data;
  return (
    <div className="grid gap-4 md:grid-cols-2">
      <Panel>
        <p className="text-sm text-muted">Doanh thu ngày {date(day)}</p>
        <p className="narrow text-5xl font-semibold">{money(f.todayRevenue)}</p>
        <p className="mt-2 text-sm text-muted">
          {f.todayInvoices} hóa đơn, lãi gộp {money(f.todayGrossProfit)}
        </p>
        <dl className="mt-6 border-t border-line pt-3 text-sm">
          <DetailRow label={`Doanh thu tháng ${Number(day.slice(5, 7))}`}>{money(f.monthRevenue)}</DetailRow>
          <DetailRow label={`Lãi gộp tháng ${Number(day.slice(5, 7))}`}>{money(f.monthGrossProfit)}</DetailRow>
        </dl>
        {f.monthMissingCost > 0 && <p className="mt-2 text-sm text-oxide">{f.monthMissingCost} mặt hàng bán trong tháng chưa có giá vốn, nên lãi gộp đang cao hơn thực tế.</p>}
      </Panel>
      <Panel title="Công nợ và kho">
        <dl className="text-sm">
          <DetailRow label="Khách đang nợ">{money(f.receivables)}</DetailRow>
          <DetailRow label="Trong đó quá hạn">{money(f.overdueReceivables)}</DetailRow>
          <DetailRow label="Nợ nhà cung cấp">{money(f.payables)}</DetailRow>
          <DetailRow label="Giá trị tồn kho">{money(f.stockValue)}</DetailRow>
          <DetailRow label="Hàng sắp hết">{f.lowStockCount} mặt hàng</DetailRow>
          <DetailRow label="Hàng tồn âm">{f.negativeStockCount} mặt hàng</DetailRow>
        </dl>
      </Panel>
    </div>
  );
}

function Sales({ manifest }: { manifest: CopyManifest }) {
  const months = manifest.sections.filter((s) => s.startsWith(SALES)).map((s) => s.slice(SALES.length)).sort().reverse();
  const [month, setMonth] = useState(months[0]);
  const sales = useCopy<CopySalesMonth>(SALES + month, manifest.asOf);
  const days = sales.data?.days;
  const total = (pick: (d: CopySalesMonth["days"][number]) => number) => money(days?.reduce((n, d) => n + pick(d), 0) ?? 0);
  return (
    <div className="space-y-4">
      <SelectField label="Tháng" className="max-w-56" value={month} onChange={setMonth} options={months.map((m) => ({ value: m, label: monthLabel(m) }))} />
      <Panel title={days && `Doanh thu ${total((d) => d.revenue)}, lãi gộp ${total((d) => d.grossProfit)}`}>
        {days && <SalesChart days={days} {...monthRange(month, manifest.asOf)} showProfit />}
        <ErrorNote error={sales.error} />
      </Panel>
      <Panel title="Theo ngày">
        <SalesDaysTable days={days} showProfit error={sales.error} />
      </Panel>
      <Panel title="Bán chạy nhất trong tháng">
        <ProductSalesTable products={sales.data?.topProducts} showProfit error={sales.error} />
      </Panel>
    </div>
  );
}

/** Tìm không phân biệt dấu và hoa thường, giống ô tìm ở trang quản trị. */
const plain = (text: string) => text.normalize("NFD").replace(/\p{M}/gu, "").replace(/đ/gi, "d").toLowerCase();

function Stock({ asOf }: { asOf: string }) {
  const [search, setSearch] = useState("");
  const [onlyLow, setOnlyLow] = useState(false);
  const stock = useCopy<StockRow[]>("stock", asOf);
  const words = plain(search).split(/\s+/).filter(Boolean);
  const rows = stock.data?.filter((s) => (!onlyLow || s.isLow || s.isNegative) && words.every((w) => plain(`${s.code} ${s.name}`).includes(w)));
  return (
    <>
      <div className="mb-4 flex flex-wrap items-center gap-4">
        <SearchBox label="Tìm theo mã hoặc tên hàng" value={search} onChange={setSearch} />
        <Checkbox label="Chỉ hàng sắp hết hoặc tồn âm" checked={onlyLow} onChange={setOnlyLow} />
      </div>
      <Panel title={rows && `${rows.length} mặt hàng, trị giá ${money(rows.reduce((n, s) => n + s.value, 0))}`}>
        <StockTable rows={rows} showCost empty="Không có mặt hàng nào phù hợp." error={stock.error} />
      </Panel>
    </>
  );
}

function Debts({ asOf }: { asOf: string }) {
  const customers = useCopy<DebtAging[]>("customer-debts", asOf);
  const suppliers = useCopy<DebtAging[]>("supplier-debts", asOf);
  return (
    <div className="space-y-4">
      <Panel title="Khách nợ cửa hàng">
        <AgingTable rows={customers.data} error={customers.error} />
      </Panel>
      <Panel title="Cửa hàng nợ nhà cung cấp">
        <AgingTable rows={suppliers.data} error={suppliers.error} />
      </Panel>
    </div>
  );
}

function Shifts({ asOf }: { asOf: string }) {
  const shifts = useCopy<ShiftReview[]>("shifts", asOf);
  return (
    <Panel title="90 ngày gần nhất">
      <ShiftsTable shifts={shifts.data} empty="Chưa có ca nào." error={shifts.error} />
    </Panel>
  );
}
