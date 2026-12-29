"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { DataTable, RowLink } from "@/components/data-table";
import { Badge, buttonClass, Checkbox, PageHeader, Panel, SearchBox } from "@/components/ui";
import { api } from "@/lib/api";
import { money, quantity } from "@/lib/format";
import { useDebounced } from "@/lib/hooks";
import type { ProductItem } from "@/lib/types";

const LIMIT = 200;

export function Products() {
  const [search, setSearch] = useState("");
  const [includeDiscontinued, setIncludeDiscontinued] = useState(false);
  const filter = { search: useDebounced(search), includeDiscontinued, take: LIMIT };
  const products = useQuery({ queryKey: ["products", filter], queryFn: () => api.get<ProductItem[]>("products", filter), placeholderData: keepPreviousData });

  return (
    <>
      <PageHeader title="Hàng và giá bán">
        <Link href="/products/edit/" className={buttonClass()}>
          <Plus aria-hidden className="size-4" />
          Thêm mặt hàng
        </Link>
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <SearchBox label="Tìm theo mã, tên hoặc tên gọi tắt" value={search} onChange={setSearch} />
        <Checkbox boxed label="Kể cả hàng ngừng bán" checked={includeDiscontinued} onChange={setIncludeDiscontinued} />
      </div>
      <Panel>
        {products.data?.length === LIMIT && <p className="mb-3 text-sm text-muted">Đang hiện {LIMIT} mặt hàng đầu tiên. Gõ tên hoặc mã để tìm hàng khác.</p>}
        <DataTable<ProductItem>
          label="Danh sách hàng hóa"
          rows={products.data}
          error={products.error}
          busy={products.isPlaceholderData}
          rowKey={(p) => p.id}
          empty="Không tìm thấy mặt hàng nào."
          columns={[
            { header: "Mã", hideBelow: "sm", cell: (p) => p.code },
            {
              header: "Tên hàng",
              wrap: true,
              cell: (p) => (
                <>
                  <RowLink href={`/products/edit/?id=${p.id}`}>{p.name}</RowLink> {p.isDiscontinued && <Badge>Ngừng bán</Badge>}
                  <span className="block text-muted sm:hidden">
                    {p.code}, còn {quantity(p.onHand)} {p.baseUnit}
                  </span>
                </>
              ),
            },
            { header: "Tồn", right: true, hideBelow: "sm", cell: (p) => `${quantity(p.onHand)} ${p.baseUnit}` },
            {
              header: "Giá lẻ",
              right: true,
              cell: (p) => {
                const priced = p.units.filter((u) => u.retailPrice !== null);
                if (priced.length === 0) return <Badge kind="warning">Chưa có giá</Badge>;
                return priced.map((u) => (
                  <span key={u.id} className="block">
                    {money(u.retailPrice!)}/{u.name}
                    {u.counterPrice !== u.retailPrice && <span className="block text-muted">Quầy bán {money(u.counterPrice!)}</span>}
                  </span>
                ));
              },
            },
          ]}
        />
      </Panel>
    </>
  );
}
