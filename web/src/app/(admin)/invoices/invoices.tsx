"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { DataTable, RowButton } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { Badge, Checkbox, PageHeader, Panel, SearchBox } from "@/components/ui";
import { api } from "@/lib/api";
import { dateTime, money, moneyOrDash, todayIso } from "@/lib/format";
import { useDebounced } from "@/lib/hooks";
import { useCan } from "@/lib/session";
import type { InvoiceListItem } from "@/lib/types";
import { InvoiceSheet } from "./invoice-sheet";

const LIMIT = 500;

export function Invoices() {
  // Tổng tiền trong ngày chỉ hiện cho người xem báo cáo: thu ngân kết toán đếm mù, không được biết trước doanh thu
  const seesTotals = useCan()("ViewReports");
  const [range, setRange] = useState(() => ({ from: todayIso(), to: todayIso() }));
  const [number, setNumber] = useState("");
  const [onlyCancelled, setOnlyCancelled] = useState(false);
  const [openId, setOpenId] = useState<string | null>(null);
  const filter = { ...range, number: useDebounced(number.trim()), take: LIMIT };
  const invoices = useQuery({ queryKey: ["invoices", filter], queryFn: () => api.get<InvoiceListItem[]>("invoices", filter), placeholderData: keepPreviousData });

  const rows = invoices.data?.filter((i) => !onlyCancelled || i.status === "Cancelled");
  const done = invoices.data?.filter((i) => i.status === "Completed") ?? [];
  const sum = (pick: (i: InvoiceListItem) => number) => money(done.reduce((n, i) => n + pick(i), 0));

  return (
    <>
      <PageHeader title="Hóa đơn" />
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <DateRange value={range} onChange={setRange} />
        <SearchBox label="Số hóa đơn, ví dụ 20261226.0001" value={number} onChange={setNumber} />
      </div>
      <Panel>
        <div className="mb-2 flex flex-wrap items-center justify-between gap-x-6 text-sm text-muted">
          <p>{seesTotals && invoices.data && `${done.length} hóa đơn, bán ${sum((i) => i.total)}, đã thu ${sum((i) => i.paid)}, ghi nợ ${sum((i) => i.debt)}`}</p>
          <Checkbox label="Chỉ hóa đơn đã hủy" checked={onlyCancelled} onChange={setOnlyCancelled} />
        </div>
        {invoices.data?.length === LIMIT && <p className="mb-3 text-sm text-oxide">Chỉ hiện {LIMIT} hóa đơn mới nhất. Hãy chọn khoảng ngày ngắn hơn để xem hết.</p>}
        <DataTable<InvoiceListItem>
          label="Danh sách hóa đơn"
          rows={rows}
          error={invoices.error}
          busy={invoices.isPlaceholderData}
          rowKey={(i) => i.id}
          empty="Không có hóa đơn nào khớp với bộ lọc."
          columns={[
            {
              header: "Số hóa đơn",
              cell: (i) => (
                <>
                  <RowButton onClick={() => setOpenId(i.id)}>{i.number}</RowButton> {i.status === "Cancelled" && <Badge kind="danger">Đã hủy</Badge>}
                  <span className="block whitespace-normal text-muted sm:hidden">
                    {dateTime(i.completedAt)}, {i.customerName}
                  </span>
                </>
              ),
            },
            { header: "Lúc", hideBelow: "sm", cell: (i) => dateTime(i.completedAt) },
            { header: "Khách hàng", hideBelow: "sm", wrap: true, cell: (i) => i.customerName },
            { header: "Thu ngân", hideBelow: "lg", cell: (i) => i.cashierName },
            { header: "Tổng tiền", right: true, cell: (i) => <span className={i.status === "Cancelled" ? "text-muted line-through" : "font-medium"}>{money(i.total)}</span> },
            { header: "Đã thu", right: true, hideBelow: "md", cell: (i) => moneyOrDash(i.paid) },
            { header: "Ghi nợ", right: true, hideBelow: "md", cell: (i) => moneyOrDash(i.debt) },
          ]}
        />
      </Panel>
      {openId && <InvoiceSheet id={openId} onClose={() => setOpenId(null)} />}
    </>
  );
}
