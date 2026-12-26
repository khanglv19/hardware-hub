"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { PageHeader, Panel } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, dateTime, methodName, money, todayIso } from "@/lib/format";
import type { ReturnItem } from "@/lib/types";

export function Returns() {
  const [range, setRange] = useState(() => ({ from: addDays(todayIso(), -29), to: todayIso() }));
  const returns = useQuery({ queryKey: ["returns", range], queryFn: () => api.get<ReturnItem[]>("returns", range), placeholderData: keepPreviousData });
  return (
    <>
      <PageHeader title="Khách trả hàng" description="Phiếu trả hàng lập tại quầy. Ở đây chỉ để xem lại." />
      <div className="mb-4">
        <DateRange value={range} onChange={setRange} />
      </div>
      <Panel>
        <DataTable<ReturnItem>
          label="Phiếu trả hàng"
          rows={returns.data}
          error={returns.error}
          busy={returns.isPlaceholderData}
          rowKey={(r) => r.id}
          empty="Không có phiếu trả hàng nào trong khoảng ngày này."
          columns={[
            { header: "Số phiếu", cell: (r) => r.number },
            { header: "Lúc", hideBelow: "sm", cell: (r) => dateTime(r.returnedAt) },
            { header: "Khách hàng", wrap: true, cell: (r) => r.partyName },
            { header: "Từ hóa đơn", hideBelow: "md", cell: (r) => r.sourceNumber ?? "Không có hóa đơn" },
            { header: "Hoàn lại", right: true, cell: (r) => money(r.refund) },
            { header: "Cách hoàn", hideBelow: "sm", cell: (r) => methodName(r.method) },
            { header: "Lý do", hideBelow: "lg", wrap: true, cell: (r) => r.reason },
          ]}
        />
      </Panel>
    </>
  );
}
