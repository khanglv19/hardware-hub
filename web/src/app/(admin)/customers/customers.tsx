"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { DataTable, RowButton } from "@/components/data-table";
import { Badge, Button, Checkbox, PageHeader, Panel, SearchBox, SuccessNote } from "@/components/ui";
import { api } from "@/lib/api";
import { money, moneyOrDash, tierName } from "@/lib/format";
import { useDebounced } from "@/lib/hooks";
import type { Customer } from "@/lib/types";
import { CustomerSheet } from "./customer-sheet";

const LIMIT = 500;

export function Customers() {
  const [search, setSearch] = useState("");
  const [includeInactive, setIncludeInactive] = useState(false);
  const [editing, setEditing] = useState<Customer | "new" | null>(null);
  const [saved, setSaved] = useState("");
  const filter = { search: useDebounced(search), includeInactive, take: LIMIT };
  const customers = useQuery({ queryKey: ["customers", filter], queryFn: () => api.get<Customer[]>("customers", filter), placeholderData: keepPreviousData });
  const open = (customer: Customer | "new") => {
    setSaved("");
    setEditing(customer);
  };

  return (
    <>
      <PageHeader title="Khách hàng" description="Khách quầy vừa thêm nhanh có hạn mức nợ bằng 0. Đặt hạn mức ở đây thì quầy mới bán nợ được.">
        <Button onClick={() => open("new")}>
          <Plus aria-hidden className="size-4" />
          Thêm khách
        </Button>
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <SearchBox label="Tìm theo tên, mã hoặc số điện thoại" value={search} onChange={setSearch} />
        <Checkbox boxed label="Kể cả khách ngừng giao dịch" checked={includeInactive} onChange={setIncludeInactive} />
      </div>
      <div className="space-y-4">
        <SuccessNote>{saved && `Đã lưu khách ${saved}.`}</SuccessNote>
        <Panel>
          <DataTable<Customer>
            label="Danh sách khách hàng"
            rows={customers.data}
            error={customers.error}
            busy={customers.isPlaceholderData}
            rowKey={(c) => c.id}
            empty="Không tìm thấy khách nào."
            columns={[
              {
                header: "Tên khách",
                wrap: true,
                cell: (c) => (
                  <>
                    <RowButton onClick={() => open(c)}>{c.name}</RowButton> {!c.isActive && <Badge>Ngừng giao dịch</Badge>}
                    <span className="block text-muted">{c.code}</span>
                  </>
                ),
              },
              { header: "Điện thoại", hideBelow: "sm", cell: (c) => c.phone },
              { header: "Nhóm giá", hideBelow: "sm", cell: (c) => tierName(c.tier) },
              { header: "Hạn mức nợ", right: true, hideBelow: "md", cell: (c) => (c.isWalkIn || c.creditLimit === 0 ? "Không cho nợ" : money(c.creditLimit)) },
              { header: "Đang nợ", right: true, cell: (c) => <span className={c.currentDebt > c.creditLimit ? "font-medium text-oxide" : ""}>{moneyOrDash(c.currentDebt)}</span> },
            ]}
          />
        </Panel>
      </div>
      {editing && (
        <CustomerSheet
          customer={editing === "new" ? null : editing}
          onClose={() => setEditing(null)}
          onSaved={(name) => {
            setEditing(null);
            setSaved(name);
          }}
        />
      )}
    </>
  );
}
