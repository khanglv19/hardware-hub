"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { DateRange } from "@/components/date-range";
import { ShiftsTable } from "@/components/report-tables";
import { Checkbox, PageHeader, Panel } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, todayIso } from "@/lib/format";
import type { ShiftReview } from "@/lib/types";

export function Shifts() {
  const [range, setRange] = useState(() => ({ from: addDays(todayIso(), -29), to: todayIso() }));
  const [onlyFlagged, setOnlyFlagged] = useState(false);
  const shifts = useQuery({ queryKey: ["shift-reviews", range], queryFn: () => api.get<ShiftReview[]>("shift-reviews", range), placeholderData: keepPreviousData });
  const flagged = shifts.data?.filter((s) => s.flags !== "None") ?? [];

  return (
    <>
      <PageHeader title="Các ca bán hàng" description="Kết quả kết toán và số lần xóa hàng của từng ca. Ca được đánh dấu khi lệch tiền nhiều, xóa đơn nhiều hoặc trả hàng ngay sau khi bán." />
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
        />
      </Panel>
    </>
  );
}
