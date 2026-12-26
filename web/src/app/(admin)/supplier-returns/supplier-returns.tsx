"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { buttonClass, PageHeader, Panel, SuccessNote } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, dateTime, methodName, money, todayIso } from "@/lib/format";
import type { ReturnItem } from "@/lib/types";

export function SupplierReturns() {
  const saved = useSearchParams().get("saved");
  const [range, setRange] = useState(() => ({ from: addDays(todayIso(), -30), to: todayIso() }));
  const returns = useQuery({ queryKey: ["supplier-returns", range], queryFn: () => api.get<ReturnItem[]>("supplier-returns", range), placeholderData: keepPreviousData });

  return (
    <>
      <PageHeader title="Trả nhà cung cấp" description="Hàng lỗi hoặc nhập nhầm trả lại nơi bán. Lưu phiếu là hàng ra khỏi kho ngay.">
        <Link href="/supplier-returns/new/" className={buttonClass()}>
          <Plus aria-hidden className="size-4" />
          Lập phiếu trả
        </Link>
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <DateRange value={range} onChange={setRange} />
      </div>
      <div className="space-y-4">
        <SuccessNote>{saved && `Đã lưu phiếu trả ${saved}.`}</SuccessNote>
        <Panel>
          <DataTable<ReturnItem>
            label="Danh sách phiếu trả nhà cung cấp"
            rows={returns.data}
            error={returns.error}
            busy={returns.isPlaceholderData}
            rowKey={(r) => r.id}
            empty="Không có phiếu trả nào trong khoảng này."
            columns={[
              { header: "Số phiếu", cell: (r) => <span className="font-medium">{r.number}</span> },
              { header: "Lúc", hideBelow: "sm", cell: (r) => dateTime(r.returnedAt) },
              { header: "Nhà cung cấp", wrap: true, cell: (r) => r.partyName },
              { header: "Lý do", hideBelow: "md", wrap: true, cell: (r) => r.reason },
              { header: "Nhận lại bằng", hideBelow: "md", cell: (r) => methodName(r.method) },
              { header: "Số tiền", right: true, cell: (r) => <span className="font-medium">{money(r.refund)}</span> },
            ]}
          />
        </Panel>
      </div>
    </>
  );
}
