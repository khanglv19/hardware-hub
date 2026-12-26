"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { Badge, Checkbox, PageHeader, Panel, SearchBox } from "@/components/ui";
import { api } from "@/lib/api";
import { money, quantity } from "@/lib/format";
import { useDebounced } from "@/lib/hooks";
import { useCan } from "@/lib/session";
import type { StockRow } from "@/lib/types";

export function Stock() {
  const seesCost = useCan()("ViewCostAndProfit");
  const [search, setSearch] = useState("");
  const [onlyLow, setOnlyLow] = useState(useSearchParams().get("low") === "1");
  const filter = { search: useDebounced(search), onlyLow };
  const stock = useQuery({ queryKey: ["reports", "stock", filter], queryFn: () => api.get<StockRow[]>("reports/stock", filter), placeholderData: keepPreviousData });

  return (
    <>
      <PageHeader title="Tồn kho" />
      <div className="mb-4 flex flex-wrap items-center gap-4">
        <SearchBox label="Tìm theo mã hoặc tên hàng" value={search} onChange={setSearch} />
        <Checkbox label="Chỉ hàng sắp hết hoặc tồn âm" checked={onlyLow} onChange={setOnlyLow} />
      </div>
      <Panel title={stock.data && `${stock.data.length} mặt hàng${seesCost ? `, trị giá ${money(stock.data.reduce((n, s) => n + s.value, 0))}` : ""}`}>
        <DataTable<StockRow>
          label="Tồn kho"
          rows={stock.data}
          error={stock.error}
          busy={stock.isPlaceholderData}
          rowKey={(s) => s.productId}
          empty={onlyLow ? "Không có mặt hàng nào sắp hết." : "Không tìm thấy mặt hàng nào."}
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
            ...(seesCost
              ? [
                  { header: "Giá vốn", right: true, hideBelow: "md" as const, cell: (s: StockRow) => money(Math.round(s.averageCost)) },
                  { header: "Trị giá", right: true, hideBelow: "sm" as const, cell: (s: StockRow) => money(s.value) },
                ]
              : []),
          ]}
        />
      </Panel>
    </>
  );
}
