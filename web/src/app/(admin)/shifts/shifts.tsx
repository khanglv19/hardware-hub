"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { ShiftsTable } from "@/components/report-tables";
import { Checkbox, PageHeader, Panel, Sheet } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, dateTime, money, todayIso } from "@/lib/format";
import type { ShiftExpense, ShiftReview } from "@/lib/types";

export function Shifts() {
  const [range, setRange] = useState(() => ({ from: addDays(todayIso(), -29), to: todayIso() }));
  const [onlyFlagged, setOnlyFlagged] = useState(false);
  const [spending, setSpending] = useState<ShiftReview | null>(null);
  const shifts = useQuery({ queryKey: ["shift-reviews", range], queryFn: () => api.get<ShiftReview[]>("shift-reviews", range), placeholderData: keepPreviousData });
  const flagged = shifts.data?.filter((s) => s.flags !== "None") ?? [];

  return (
    <>
      <PageHeader title="Các ca bán hàng" description="Kết quả kết toán, tiền chi vặt và số lần xóa hàng của từng ca. Ca được đánh dấu khi lệch tiền nhiều, xóa đơn nhiều hoặc trả hàng ngay sau khi bán." />
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <DateRange value={range} onChange={setRange} />
        <Checkbox boxed label={`Chỉ ca cần xem lại (${flagged.length})`} checked={onlyFlagged} onChange={setOnlyFlagged} />
      </div>
      <Panel>
        <ShiftsTable
          shifts={shifts.data && (onlyFlagged ? flagged : shifts.data)}
          empty={onlyFlagged ? "Không có ca nào cần xem lại." : "Không có ca nào trong khoảng ngày này."}
          error={shifts.error}
          busy={shifts.isPlaceholderData}
          logHref={(s) => `/counter-actions/?shift=${s.shiftId}&from=${s.openedAt.slice(0, 10)}&to=${(s.closedAt ?? todayIso()).slice(0, 10)}`}
          onExpenses={setSpending}
        />
      </Panel>
      {spending && <ShiftExpenses shift={spending} onClose={() => setSpending(null)} />}
    </>
  );
}

function ShiftExpenses({ shift, onClose }: { shift: ShiftReview; onClose: () => void }) {
  const expenses = useQuery({ queryKey: ["shift-reviews", shift.shiftId, "expenses"], queryFn: () => api.get<ShiftExpense[]>(`shift-reviews/${shift.shiftId}/expenses`) });
  return (
    <Sheet title="Chi vặt trong ca" onClose={onClose}>
      <p className="mb-4 text-sm text-muted">
        {shift.cashierName} mở ca lúc {dateTime(shift.openedAt)}. Tiền đã chi: <span className="font-medium text-ink">{money(shift.expenses)}</span>
      </p>
      <DataTable<ShiftExpense>
        label="Các khoản chi vặt"
        rows={expenses.data}
        rowKey={(e) => e.number}
        empty="Ca này không có khoản chi nào."
        error={expenses.error}
        columns={[
          { header: "Lúc", cell: (e) => dateTime(e.at) },
          {
            header: "Chi vào việc gì",
            wrap: true,
            cell: (e) => (
              <>
                {e.note}
                <span className="block text-muted">{e.number}</span>
                {e.cancelReason !== null && <span className="block text-oxide">Đã hủy: {e.cancelReason}</span>}
              </>
            ),
          },
          { header: "Số tiền", right: true, cell: (e) => <span className={e.cancelReason === null ? "" : "text-muted line-through"}>{money(e.amount)}</span> },
        ]}
      />
    </Sheet>
  );
}
