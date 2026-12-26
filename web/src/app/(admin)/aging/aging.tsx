"use client";

import { useQuery } from "@tanstack/react-query";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { AgingTable } from "@/components/report-tables";
import { Segments } from "@/components/segments";
import { PageHeader, Panel } from "@/components/ui";
import { api } from "@/lib/api";
import { money } from "@/lib/format";
import { useCan } from "@/lib/session";
import type { DebtAging } from "@/lib/types";

const parties = [
  { value: "Customer", label: "Khách nợ cửa hàng" },
  { value: "Supplier", label: "Cửa hàng nợ nhà cung cấp" },
] as const;

export function Aging() {
  const can = useCan();
  const [party, setParty] = useState<"Customer" | "Supplier">(useSearchParams().get("party") === "Supplier" ? "Supplier" : "Customer");
  const aging = useQuery({ queryKey: ["reports", "aging", party], queryFn: () => api.get<DebtAging[]>("reports/debt-aging", { party }) });
  const total = (pick: (a: DebtAging) => number) => money(aging.data?.reduce((n, a) => n + pick(a), 0) ?? 0);

  return (
    <>
      <PageHeader title="Tuổi nợ" description="Tiền nợ chia theo số ngày tính từ lúc phát sinh. Nợ càng lâu càng khó thu." />
      <Segments label="Xem nợ của ai" options={parties} value={party} onChange={setParty} />
      <Panel title={aging.data && `Tổng ${total((a) => a.total)}, quá hạn ${total((a) => a.overdue)}`}>
        <AgingTable
          rows={aging.data}
          error={aging.error}
          debtHref={can(party === "Supplier" ? "ReceiveGoods" : "CollectDebt") ? (a) => `/${party === "Supplier" ? "supplier" : "customer"}-debts/?id=${a.partyId}` : undefined}
        />
      </Panel>
    </>
  );
}
