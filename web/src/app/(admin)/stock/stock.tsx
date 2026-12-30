"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { StockTable } from "@/components/report-tables";
import { Checkbox, PageHeader, Panel, SearchBox } from "@/components/ui";
import { api } from "@/lib/api";
import { money } from "@/lib/format";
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
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <SearchBox label="Tìm theo mã hoặc tên hàng" value={search} onChange={setSearch} />
        <Checkbox boxed label="Chỉ hàng sắp hết hoặc tồn âm" checked={onlyLow} onChange={setOnlyLow} />
      </div>
      <Panel title={stock.data && `${stock.data.length} mặt hàng${seesCost ? `, trị giá ${money(stock.data.reduce((n, s) => n + s.value, 0))}` : ""}`}>
        <StockTable rows={stock.data} showCost={seesCost} empty={onlyLow ? "Không có mặt hàng nào sắp hết." : "Không tìm thấy mặt hàng nào."} error={stock.error} busy={stock.isPlaceholderData} />
      </Panel>
    </>
  );
}
