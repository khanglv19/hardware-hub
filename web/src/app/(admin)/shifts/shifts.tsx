"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { Badge, Checkbox, PageHeader, Panel } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, dateTime, money, todayIso } from "@/lib/format";
import { shiftFlags } from "@/lib/shift-flags";
import type { ShiftReview } from "@/lib/types";

export function Shifts() {
  const [range, setRange] = useState(() => ({ from: addDays(todayIso(), -29), to: todayIso() }));
  const [onlyFlagged, setOnlyFlagged] = useState(false);
  const shifts = useQuery({ queryKey: ["shift-reviews", range], queryFn: () => api.get<ShiftReview[]>("shift-reviews", range), placeholderData: keepPreviousData });
  const flagged = shifts.data?.filter((s) => s.flags !== "None") ?? [];

  return (
    <>
      <PageHeader title="Các ca bán hàng" description="Kết quả kết toán và số lần xóa hàng của từng ca. Ca được đánh dấu khi lệch tiền nhiều, xóa đơn nhiều hoặc trả hàng ngay sau khi bán." />
      <div className="mb-4 flex flex-wrap items-center gap-4">
        <DateRange value={range} onChange={setRange} />
        <Checkbox label={`Chỉ ca cần xem lại (${flagged.length})`} checked={onlyFlagged} onChange={setOnlyFlagged} />
      </div>
      <Panel>
        <DataTable<ShiftReview>
          label="Các ca bán hàng"
          rows={shifts.data && (onlyFlagged ? flagged : shifts.data)}
          error={shifts.error}
          busy={shifts.isPlaceholderData}
          rowKey={(s) => s.shiftId}
          empty={onlyFlagged ? "Không có ca nào cần xem lại." : "Không có ca nào trong khoảng ngày này."}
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
            { header: "Phải có", right: true, hideBelow: "md", cell: (s) => (s.expectedCash === null ? "Chưa có" : money(s.expectedCash)) },
            { header: "Đếm được", right: true, hideBelow: "md", cell: (s) => (s.countedCash === null ? "Chưa có" : money(s.countedCash)) },
            { header: "Chênh lệch", right: true, cell: (s) => (s.variance === null ? "Chưa có" : <span className={s.variance < 0 ? "text-oxide" : ""}>{s.variance > 0 && "+"}{money(s.variance)}</span>) },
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
                  <Link href={`/counter-actions/?shift=${s.shiftId}&from=${s.openedAt.slice(0, 10)}&to=${(s.closedAt ?? todayIso()).slice(0, 10)}`} className="text-steel underline-offset-4 hover:underline">
                    Xem nhật ký
                  </Link>
                </span>
              ),
            },
          ]}
        />
      </Panel>
    </>
  );
}
