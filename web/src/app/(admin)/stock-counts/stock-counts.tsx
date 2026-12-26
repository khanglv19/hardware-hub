"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { Badge, Button, Checkbox, ErrorNote, PageHeader, Panel, SelectField, Sheet, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { dateTime } from "@/lib/format";
import type { Catalog, StockCount, StockCountListItem } from "@/lib/types";
import { CountStatus } from "./count-status";

export function StockCounts() {
  const [starting, setStarting] = useState(false);
  const counts = useQuery({ queryKey: ["stock-counts"], queryFn: () => api.get<StockCountListItem[]>("stock-counts") });
  return (
    <>
      <PageHeader title="Kiểm kho" description="Đếm hàng thật rồi so với sổ. Quầy vẫn bán được trong lúc đang đếm.">
        <Button onClick={() => setStarting(true)}>
          <Plus aria-hidden className="size-4" />
          Bắt đầu kiểm
        </Button>
      </PageHeader>
      <Panel>
        <DataTable<StockCountListItem>
          label="Danh sách phiếu kiểm kho"
          rows={counts.data}
          error={counts.error}
          rowKey={(c) => c.id}
          empty="Chưa kiểm kho lần nào."
          columns={[
            {
              header: "Số phiếu",
              cell: (c) => (
                <Link href={`/stock-counts/detail/?id=${c.id}`} className="font-medium text-steel underline-offset-4 hover:underline">
                  {c.number}
                </Link>
              ),
            },
            { header: "Phạm vi", wrap: true, hideBelow: "sm", cell: (c) => c.scope },
            { header: "Bắt đầu", hideBelow: "md", cell: (c) => dateTime(c.startedAt) },
            { header: "Tình trạng", cell: (c) => <CountStatus status={c.status} /> },
            { header: "Đã đếm", right: true, cell: (c) => `${c.counted}/${c.lines}` },
            // Đang đếm thì chưa cho biết có lệch hay không, để người đếm không bị ảnh hưởng
            { header: "Mặt hàng lệch", right: true, cell: (c) => (c.status === "Counting" ? "" : c.variances > 0 ? <Badge kind="warning">{c.variances}</Badge> : "0") },
          ]}
        />
      </Panel>
      {starting && <StartSheet onClose={() => setStarting(false)} />}
    </>
  );
}

function StartSheet({ onClose }: { onClose: () => void }) {
  const router = useRouter();
  const queries = useQueryClient();
  const [categoryId, setCategoryId] = useState("");
  const [search, setSearch] = useState("");
  const [onlyInStock, setOnlyInStock] = useState(false);
  const catalog = useQuery({ queryKey: ["catalog"], queryFn: () => api.get<Catalog>("catalog") });
  const category = catalog.data?.categories.find((c) => c.id === categoryId);
  const start = useMutation({
    mutationFn: () => {
      const text = search.trim();
      const scope = category && (text ? `${category.name}, hàng có "${text}"` : category.name);
      return api.post<StockCount>("stock-counts", { scope: scope ?? null, categoryId: categoryId || null, search: text || null, onlyInStock });
    },
    onSuccess: (count) => {
      void queries.invalidateQueries({ queryKey: ["stock-counts"] });
      router.push(`/stock-counts/detail/?id=${count.id}`);
    },
  });
  return (
    <Sheet title="Bắt đầu kiểm kho" onClose={onClose}>
      <form
        className="space-y-4"
        onSubmit={(e) => {
          e.preventDefault();
          start.mutate();
        }}
      >
        <SelectField label="Nhóm hàng cần kiểm" value={categoryId} onChange={setCategoryId} options={[{ value: "", label: "Toàn bộ kho" }, ...(catalog.data?.categories ?? []).map((c) => ({ value: c.id, label: c.name }))]} />
        <TextField label="Chỉ hàng có chữ" hint="Để trống thì lấy hết. Ví dụ: ống 21" value={search} onChange={setSearch} />
        <Checkbox label="Chỉ kiểm hàng đang còn tồn trên sổ" checked={onlyInStock} onChange={setOnlyInStock} />
        <ErrorNote error={start.error ?? catalog.error} />
        <Button type="submit" disabled={start.isPending || start.isSuccess}>
          {start.isPending ? "Đang lập phiếu…" : "Lập phiếu kiểm"}
        </Button>
      </form>
    </Sheet>
  );
}
