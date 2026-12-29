import Link from "next/link";
import { useState } from "react";
import { Button, ErrorNote } from "./ui";

export interface Column<T> {
  header: string;
  cell: (row: T) => React.ReactNode;
  right?: boolean;
  /** Ẩn cột ít quan trọng trên màn hình hẹp. */
  hideBelow?: "sm" | "md" | "lg" | "xl";
  wrap?: boolean;
}

const hidden = { sm: "hidden sm:table-cell", md: "hidden md:table-cell", lg: "hidden lg:table-cell", xl: "hidden xl:table-cell" };

interface Props<T> {
  label: string;
  columns: Column<T>[];
  rows: T[] | undefined;
  rowKey: (row: T, index: number) => string;
  empty: string;
  error?: unknown;
  /** Đang tải lại thì giữ bảng cũ và làm mờ, không để trang giật. */
  busy?: boolean;
  /** Giữ tiêu đề cột ở mép trên khi cuộn. Tắt khi bảng nằm trong khung cuộn riêng. */
  pinned?: boolean;
  /** Bảng nhập liệu cần thấy hết các dòng thì tắt chia đợt. */
  showAll?: boolean;
}

const PAGE = 50;

/** Bấm vào chỗ trống của dòng thì mở chi tiết, như bấm vào tên ở đầu dòng. Đang bôi đen chữ để chép thì thôi. */
function openRow(event: React.MouseEvent<HTMLTableRowElement>) {
  if ((event.target as Element).closest("a, button, input, select, summary, label") || window.getSelection()?.toString()) return;
  event.currentTarget.querySelector<HTMLElement>("[data-open]")?.click();
}

/** Khung chờ cao gần bằng bảng thật để trang không giật khi có dữ liệu. */
function Loading() {
  return (
    <div role="status" className="space-y-3 py-3">
      <span className="sr-only">Đang tải…</span>
      {[88, 72, 94, 64, 80].map((width) => (
        <div key={width} aria-hidden className="h-4 rounded-md bg-steel-wash motion-safe:animate-pulse" style={{ width: `${width}%` }} />
      ))}
    </div>
  );
}

export function DataTable<T>({ label, columns, rows, rowKey, empty, error, busy, pinned = true, showAll }: Props<T>) {
  const [shown, setShown] = useState(PAGE);
  if (error) return <ErrorNote error={error} />;
  if (!rows) return <Loading />;
  if (rows.length === 0) return <p className="py-10 text-center text-sm text-muted">{empty}</p>;
  const cellClass = (c: Column<T>) => `px-3 py-2 ${c.right ? "text-right" : "text-left"} ${c.wrap ? "" : "whitespace-nowrap"} ${c.hideBelow ? hidden[c.hideBelow] : ""}`;
  return (
    <div className={`-mx-4 overflow-x-auto sm:-mx-5 ${pinned ? "xl:overflow-visible" : ""} ${busy ? "opacity-60" : ""}`} role="region" aria-label={label} tabIndex={0}>
      <table className="w-full border-separate border-spacing-0 text-sm">
        <thead className={pinned ? "pinned" : ""}>
          <tr className="text-muted [&>th]:border-b [&>th]:border-line">
            {columns.map((c, i) => (
              <th key={c.header} scope="col" className={`${cellClass(c)} font-medium ${i === 0 ? "pl-4 sm:pl-5" : ""} ${i === columns.length - 1 ? "pr-4 sm:pr-5" : ""}`}>
                {c.header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {(showAll ? rows : rows.slice(0, shown)).map((row, index) => (
            <tr key={rowKey(row, index)} onClick={openRow} className="hover:bg-steel-wash [&:last-child>td]:border-0 [&>td]:border-b [&>td]:border-line">
              {columns.map((c, i) => (
                <td key={c.header} className={`${cellClass(c)} ${i === 0 ? "pl-4 sm:pl-5" : ""} ${i === columns.length - 1 ? "pr-4 sm:pr-5" : ""}`}>
                  {c.cell(row)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
      {!showAll && rows.length > shown && (
        <p className="flex flex-wrap items-center gap-3 px-4 pt-3 text-sm text-muted sm:px-5">
          <Button kind="secondary" onClick={() => setShown(shown + PAGE)}>
            Hiện thêm {Math.min(PAGE, rows.length - shown)} dòng
          </Button>
          Đang hiện {shown}/{rows.length}
        </p>
      )}
    </div>
  );
}

/** Nút trông như liên kết, đặt ở ô đầu của dòng để mở chi tiết. */
export function RowButton({ onClick, children }: { onClick: () => void; children: React.ReactNode }) {
  return (
    <button type="button" data-open onClick={onClick} className="text-left font-medium text-steel underline-offset-4 hover:underline">
      {children}
    </button>
  );
}

/** Như RowButton nhưng mở một trang khác. */
export function RowLink({ href, children }: { href: string; children: React.ReactNode }) {
  return (
    <Link data-open href={href} className="font-medium text-steel underline-offset-4 hover:underline">
      {children}
    </Link>
  );
}
