"use client";

import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { PageHeader, Panel } from "@/components/ui";
import { api } from "@/lib/api";
import { money } from "@/lib/format";
import { useCan } from "@/lib/session";
import type { DebtAging } from "@/lib/types";

const parties = [
  { value: "Customer", label: "Khách nợ cửa hàng" },
  { value: "Supplier", label: "Cửa hàng nợ nhà cung cấp" },
];

export function Aging() {
  const can = useCan();
  const [party, setParty] = useState(useSearchParams().get("party") === "Supplier" ? "Supplier" : "Customer");
  const aging = useQuery({ queryKey: ["reports", "aging", party], queryFn: () => api.get<DebtAging[]>("reports/debt-aging", { party }) });
  const total = (pick: (a: DebtAging) => number) => money(aging.data?.reduce((n, a) => n + pick(a), 0) ?? 0);

  return (
    <>
      <PageHeader title="Tuổi nợ" description="Tiền nợ chia theo số ngày tính từ lúc phát sinh. Nợ càng lâu càng khó thu." />
      <div className="mb-4 inline-flex rounded border border-line bg-white p-0.5" role="group" aria-label="Xem nợ của ai">
        {parties.map((p) => (
          <button key={p.value} type="button" aria-pressed={party === p.value} onClick={() => setParty(p.value)} className={`min-h-9 rounded-sm px-3 text-sm ${party === p.value ? "bg-steel font-medium text-white" : "hover:bg-steel-wash"}`}>
            {p.label}
          </button>
        ))}
      </div>
      <Panel title={aging.data && `Tổng ${total((a) => a.total)}, quá hạn ${total((a) => a.overdue)}`}>
        <DataTable<DebtAging>
          label="Tuổi nợ"
          rows={aging.data}
          error={aging.error}
          rowKey={(a) => a.partyId}
          empty="Không có khoản nợ nào."
          columns={[
            {
              header: "Tên",
              wrap: true,
              cell: (a) => (
                <>
                  {can(party === "Supplier" ? "ReceiveGoods" : "CollectDebt") ? (
                    <Link href={`/${party === "Supplier" ? "supplier" : "customer"}-debts/?id=${a.partyId}`} className="font-medium text-steel underline-offset-4 hover:underline">
                      {a.name}
                    </Link>
                  ) : (
                    <span className="font-medium">{a.name}</span>
                  )}
                  {a.phone && <span className="block text-muted">{a.phone}</span>}
                </>
              ),
            },
            { header: "Tổng nợ", right: true, cell: (a) => <span className="font-medium">{money(a.total)}</span> },
            { header: "Quá hạn", right: true, cell: (a) => <span className={a.overdue > 0 ? "text-oxide" : ""}>{money(a.overdue)}</span> },
            { header: "Đến 30 ngày", right: true, hideBelow: "md", cell: (a) => money(a.current) },
            { header: "31 đến 60", right: true, hideBelow: "md", cell: (a) => money(a.days31To60) },
            { header: "61 đến 90", right: true, hideBelow: "md", cell: (a) => money(a.days61To90) },
            { header: "Trên 90", right: true, hideBelow: "md", cell: (a) => money(a.over90) },
          ]}
        />
      </Panel>
    </>
  );
}
