"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { Badge, inputClass, PageHeader, Panel, SearchBox } from "@/components/ui";
import { api } from "@/lib/api";
import { dateTime, quantity, todayIso } from "@/lib/format";
import { useDebounced } from "@/lib/hooks";
import type { CounterAction } from "@/lib/types";

const LIMIT = 1000;

const kinds: Record<string, string> = {
  AddItem: "Thêm hàng",
  IncreaseQuantity: "Tăng số lượng",
  DecreaseQuantity: "Giảm số lượng",
  RemoveLine: "Xóa dòng",
  ClearOrder: "Xóa cả giỏ",
  DiscardHeldOrder: "Bỏ đơn treo",
  ChangeCustomer: "Đổi khách",
  ChangeUnit: "Đổi đơn vị",
  Reprint: "In lại hóa đơn",
  HoldOrder: "Treo đơn",
  ResumeOrder: "Mở lại đơn treo",
};
const attention = new Set(["DecreaseQuantity", "RemoveLine", "ClearOrder", "DiscardHeldOrder", "Reprint"]);

function change(a: CounterAction): string {
  const unit = a.unitName ? ` ${a.unitName}` : "";
  if (a.quantityBefore !== null && a.quantityAfter !== null) return `${quantity(a.quantityBefore)} thành ${quantity(a.quantityAfter)}${unit}`;
  const value = a.quantityAfter ?? a.quantityBefore;
  return value === null ? "" : quantity(value) + unit;
}

export function CounterActions() {
  const params = useSearchParams();
  const shiftId = params.get("shift");
  const [range, setRange] = useState(() => ({ from: params.get("from") ?? todayIso(), to: params.get("to") ?? todayIso() }));
  const [kind, setKind] = useState("");
  const [search, setSearch] = useState("");
  const filter = { ...range, kind, shiftId, search: useDebounced(search.trim()), take: LIMIT };
  const actions = useQuery({ queryKey: ["counter-actions", filter], queryFn: () => api.get<CounterAction[]>("counter-actions", filter), placeholderData: keepPreviousData });

  return (
    <>
      <PageHeader title="Nhật ký tại quầy" description="Mọi thao tác trên giỏ hàng, kể cả khi đơn không được thanh toán. Không ai sửa hay xóa được nhật ký này." />
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <DateRange value={range} onChange={setRange} />
        <select aria-label="Loại thao tác" className={`${inputClass} sm:w-auto`} value={kind} onChange={(e) => setKind(e.target.value)}>
          <option value="">Mọi thao tác</option>
          {Object.entries(kinds).map(([value, label]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </select>
        <SearchBox label="Thu ngân, mã đơn hoặc tên hàng" value={search} onChange={setSearch} />
      </div>
      {shiftId && (
        <p className="mb-4 text-sm">
          Đang xem nhật ký của một ca.{" "}
          <Link href="/counter-actions/" className="font-medium text-steel underline underline-offset-4">
            Xem mọi ca
          </Link>
        </p>
      )}
      <Panel>
        {actions.data?.length === LIMIT && <p className="mb-3 text-sm text-oxide">Chỉ hiện {LIMIT} thao tác mới nhất. Hãy chọn khoảng ngày ngắn hơn để xem hết.</p>}
        <DataTable<CounterAction>
          label="Nhật ký tại quầy"
          rows={actions.data}
          error={actions.error}
          busy={actions.isPlaceholderData}
          rowKey={(_, index) => String(index)}
          empty="Không có thao tác nào khớp với bộ lọc."
          columns={[
            { header: "Lúc", cell: (a) => dateTime(a.at) },
            { header: "Thu ngân", hideBelow: "sm", cell: (a) => a.cashierName },
            { header: "Thao tác", cell: (a) => <Badge kind={attention.has(a.kind) ? "warning" : "neutral"}>{kinds[a.kind] ?? a.kind}</Badge> },
            { header: "Mặt hàng", wrap: true, cell: (a) => a.productName ?? a.details },
            { header: "Số lượng", hideBelow: "sm", cell: change },
            { header: "Mã đơn", hideBelow: "md", cell: (a) => a.documentNumber },
          ]}
        />
      </Panel>
    </>
  );
}
