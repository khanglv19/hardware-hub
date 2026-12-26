import { ErrorNote } from "./ui";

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
}

export function DataTable<T>({ label, columns, rows, rowKey, empty, error, busy }: Props<T>) {
  if (error) return <ErrorNote error={error} />;
  if (!rows) return <p className="py-6 text-sm text-muted">Đang tải…</p>;
  if (rows.length === 0) return <p className="py-6 text-sm text-muted">{empty}</p>;
  const cellClass = (c: Column<T>) => `px-3 py-2 ${c.right ? "text-right" : "text-left"} ${c.wrap ? "" : "whitespace-nowrap"} ${c.hideBelow ? hidden[c.hideBelow] : ""}`;
  return (
    <div className={`-mx-4 overflow-x-auto sm:-mx-5 ${busy ? "opacity-60" : ""}`} role="region" aria-label={label} tabIndex={0}>
      <table className="w-full text-sm">
        <thead>
          <tr className="border-b border-line text-muted">
            {columns.map((c, i) => (
              <th key={c.header} scope="col" className={`${cellClass(c)} font-medium ${i === 0 ? "pl-4 sm:pl-5" : ""} ${i === columns.length - 1 ? "pr-4 sm:pr-5" : ""}`}>
                {c.header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row, index) => (
            <tr key={rowKey(row, index)} className="border-b border-line/60 last:border-0 hover:bg-steel-wash/60">
              {columns.map((c, i) => (
                <td key={c.header} className={`${cellClass(c)} ${i === 0 ? "pl-4 sm:pl-5" : ""} ${i === columns.length - 1 ? "pr-4 sm:pr-5" : ""}`}>
                  {c.cell(row)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** Nút trông như liên kết, đặt ở ô đầu của dòng để mở chi tiết. */
export function RowButton({ onClick, children }: { onClick: () => void; children: React.ReactNode }) {
  return (
    <button type="button" onClick={onClick} className="text-left font-medium text-steel underline-offset-4 hover:underline">
      {children}
    </button>
  );
}
