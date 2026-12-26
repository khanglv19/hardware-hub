"use client";

import { useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { DataTable, RowButton } from "@/components/data-table";
import { Badge, Button, PageHeader, Panel, SuccessNote } from "@/components/ui";
import { api } from "@/lib/api";
import { date } from "@/lib/format";
import type { Promotion } from "@/lib/types";
import { PromotionSheet } from "./promotion-sheet";

export function Promotions() {
  const [editing, setEditing] = useState<Promotion | "new" | null>(null);
  const [saved, setSaved] = useState("");
  const promotions = useQuery({ queryKey: ["promotions"], queryFn: () => api.get<Promotion[]>("promotions") });
  const open = (promotion: Promotion | "new") => {
    setSaved("");
    setEditing(promotion);
  };
  return (
    <>
      <PageHeader title="Khuyến mãi" description="Quầy tự giảm giá trong thời gian chạy. Một mặt hàng có nhiều chương trình thì lấy giá thấp nhất.">
        <Button onClick={() => open("new")}>
          <Plus aria-hidden className="size-4" />
          Thêm chương trình
        </Button>
      </PageHeader>
      <div className="space-y-4">
        <SuccessNote>{saved && `Đã lưu chương trình ${saved}.`}</SuccessNote>
        <Panel>
          <DataTable<Promotion>
            label="Chương trình khuyến mãi"
            rows={promotions.data}
            error={promotions.error}
            rowKey={(p) => p.id}
            empty="Chưa có chương trình khuyến mãi nào."
            columns={[
              { header: "Chương trình", wrap: true, cell: (p) => <RowButton onClick={() => open(p)}>{p.name}</RowButton> },
              { header: "Trạng thái", cell: (p) => <Badge kind={p.statusText === "Đang chạy" ? "good" : p.statusText === "Sắp chạy" ? "warning" : "neutral"}>{p.statusText}</Badge> },
              { header: "Mức giảm", hideBelow: "sm", cell: (p) => p.discountText },
              { header: "Thời gian", hideBelow: "md", cell: (p) => `${date(p.startDate)} đến ${date(p.endDate)}` },
              { header: "Mặt hàng", right: true, hideBelow: "sm", cell: (p) => p.products.length },
            ]}
          />
        </Panel>
      </div>
      {editing && (
        <PromotionSheet
          promotion={editing === "new" ? null : editing}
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
