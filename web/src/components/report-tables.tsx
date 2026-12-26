import Link from "next/link";
import { date, dateTime, money, quantity } from "@/lib/format";
import { shiftFlags } from "@/lib/shift-flags";
import type { DebtAging, ProductSales, SalesDay, ShiftReview, StockRow } from "@/lib/types";
import { type Column, DataTable } from "./data-table";
import { Badge } from "./ui";

// Các bảng báo cáo dùng chung cho trang quản trị (số liệu trực tiếp) và trang bản sao (số liệu gửi lên cloud).
interface State {
  error?: unknown;
  busy?: boolean;
}

export function SalesDaysTable({ days, showProfit, ...state }: State & { days: SalesDay[] | undefined; showProfit: boolean }) {
  const profit: Column<SalesDay>[] = showProfit ? [{ header: "Lãi gộp", right: true, cell: (d) => money(d.grossProfit) }] : [];
  return (
    <DataTable<SalesDay>
      label="Doanh thu theo ngày"
      rows={days && [...days].reverse()}
      rowKey={(d) => d.date}
      empty="Không có hóa đơn nào trong khoảng ngày này."
      {...state}
      columns={[
        { header: "Ngày", cell: (d) => date(d.date) },
        { header: "Hóa đơn", right: true, hideBelow: "sm", cell: (d) => d.invoices },
        { header: "Doanh thu", right: true, cell: (d) => money(d.revenue) },
        ...profit,
        { header: "Tiền mặt", right: true, hideBelow: "md", cell: (d) => money(d.cash) },
        { header: "Chuyển khoản, ví", right: true, hideBelow: "md", cell: (d) => money(d.transfer) },
        { header: "Ghi nợ", right: true, hideBelow: "md", cell: (d) => money(d.debt) },
        { header: "Khách trả hàng", right: true, hideBelow: "lg", cell: (d) => money(d.returns) },
      ]}
    />
  );
}

export function ProductSalesTable({ products, showProfit, ...state }: State & { products: ProductSales[] | undefined; showProfit: boolean }) {
  const profit: Column<ProductSales>[] = showProfit
    ? [
        {
          header: "Lãi gộp",
          right: true,
          hideBelow: "sm",
          cell: (p) => (
            <>
              {money(p.grossProfit)}
              {p.missingCost && <span className="block text-oxide">Chưa có giá vốn</span>}
            </>
          ),
        },
      ]
    : [];
  return (
    <DataTable<ProductSales>
      label="Doanh thu theo mặt hàng"
      rows={products}
      rowKey={(p) => p.productId}
      empty="Chưa bán mặt hàng nào trong khoảng ngày này."
      {...state}
      columns={[
        { header: "Mã", hideBelow: "sm", cell: (p) => p.code },
        { header: "Tên hàng", wrap: true, cell: (p) => p.name },
        { header: "Số lượng", right: true, cell: (p) => `${quantity(p.baseQuantity)} ${p.baseUnit}` },
        { header: "Doanh thu", right: true, cell: (p) => money(p.revenue) },
        ...profit,
      ]}
    />
  );
}

export function StockTable({ rows, showCost, empty, ...state }: State & { rows: StockRow[] | undefined; showCost: boolean; empty: string }) {
  const cost: Column<StockRow>[] = showCost
    ? [
        { header: "Giá vốn", right: true, hideBelow: "md", cell: (s) => money(Math.round(s.averageCost)) },
        { header: "Trị giá", right: true, hideBelow: "sm", cell: (s) => money(s.value) },
      ]
    : [];
  return (
    <DataTable<StockRow>
      label="Tồn kho"
      rows={rows}
      rowKey={(s) => s.productId}
      empty={empty}
      {...state}
      columns={[
        { header: "Mã", hideBelow: "sm", cell: (s) => s.code },
        {
          header: "Tên hàng",
          wrap: true,
          cell: (s) => (
            <>
              {s.name} {s.isNegative ? <Badge kind="danger">Tồn âm</Badge> : s.isLow && <Badge kind="warning">Sắp hết</Badge>}
            </>
          ),
        },
        { header: "Nhóm hàng", hideBelow: "lg", cell: (s) => s.category },
        { header: "Tồn", right: true, cell: (s) => `${quantity(s.onHand)} ${s.baseUnit}` },
        { header: "Tồn tối thiểu", right: true, hideBelow: "sm", cell: (s) => quantity(s.minStock) },
        ...cost,
      ]}
    />
  );
}

export function AgingTable({ rows, debtHref, ...state }: State & { rows: DebtAging[] | undefined; debtHref?: (row: DebtAging) => string }) {
  return (
    <DataTable<DebtAging>
      label="Tuổi nợ"
      rows={rows}
      rowKey={(a) => a.partyId}
      empty="Không có khoản nợ nào."
      {...state}
      columns={[
        {
          header: "Tên",
          wrap: true,
          cell: (a) => (
            <>
              {debtHref ? (
                <Link href={debtHref(a)} className="font-medium text-steel underline-offset-4 hover:underline">
                  {a.name}
                </Link>
              ) : (
                <span className="font-medium">{a.name}</span>
              )}
              {a.phone && <span className="block text-muted">{a.phone}</span>}
            </>
          ),
        },
        { header: "Tổng nợ", right: true, cell: (a) => <span className="font-medium">{money(a.total)}</span> },
        { header: "Quá hạn", right: true, cell: (a) => <span className={a.overdue > 0 ? "text-oxide" : ""}>{money(a.overdue)}</span> },
        { header: "Đến 30 ngày", right: true, hideBelow: "md", cell: (a) => money(a.current) },
        { header: "31 đến 60", right: true, hideBelow: "md", cell: (a) => money(a.days31To60) },
        { header: "61 đến 90", right: true, hideBelow: "md", cell: (a) => money(a.days61To90) },
        { header: "Trên 90", right: true, hideBelow: "md", cell: (a) => money(a.over90) },
      ]}
    />
  );
}

export function ShiftsTable({ shifts, empty, logHref, ...state }: State & { shifts: ShiftReview[] | undefined; empty: string; logHref?: (shift: ShiftReview) => string }) {
  const cash = (value: number | null) => (value === null ? "Chưa có" : money(value));
  return (
    <DataTable<ShiftReview>
      label="Các ca bán hàng"
      rows={shifts}
      rowKey={(s) => s.shiftId}
      empty={empty}
      {...state}
      columns={[
        {
          header: "Ca",
          cell: (s) => (
            <>
              <span className="font-medium">{s.cashierName}</span>
              <span className="block text-muted">{dateTime(s.openedAt)}</span>
            </>
          ),
        },
        { header: "Kết toán", hideBelow: "lg", cell: (s) => (s.closedAt ? dateTime(s.closedAt) : "Đang mở") },
        { header: "Phải có", right: true, hideBelow: "md", cell: (s) => cash(s.expectedCash) },
        { header: "Đếm được", right: true, hideBelow: "md", cell: (s) => cash(s.countedCash) },
        {
          header: "Chênh lệch",
          right: true,
          cell: (s) => (
            <span className={(s.variance ?? 0) < 0 ? "text-oxide" : ""}>
              {(s.variance ?? 0) > 0 && "+"}
              {cash(s.variance)}
            </span>
          ),
        },
        { header: "Xóa, bỏ đơn", right: true, hideBelow: "sm", cell: (s) => s.removals },
        { header: "In lại", right: true, hideBelow: "lg", cell: (s) => s.reprints },
        {
          header: "Dấu hiệu",
          cell: (s) => (
            <span className="flex flex-col items-start gap-1">
              {shiftFlags(s).map((f) => (
                <Badge key={f} kind="warning">
                  {f}
                </Badge>
              ))}
              {logHref && (
                <Link href={logHref(s)} className="text-steel underline-offset-4 hover:underline">
                  Xem nhật ký
                </Link>
              )}
            </span>
          ),
        },
      ]}
    />
  );
}
