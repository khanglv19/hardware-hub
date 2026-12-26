"use client";

import { useQuery } from "@tanstack/react-query";
import { useSearchParams } from "next/navigation";
import { BackLink, ErrorNote, PageHeader } from "@/components/ui";
import { api } from "@/lib/api";
import { money, quantity } from "@/lib/format";
import { useCan } from "@/lib/session";
import type { Catalog, ProductDetail } from "@/lib/types";
import { PriceEditor } from "./price-editor";
import { ProductForm } from "./product-form";

export function ProductPage() {
  const params = useSearchParams();
  const id = params.get("id");
  const seesCost = useCan()("ViewCostAndProfit");
  const catalog = useQuery({ queryKey: ["catalog"], queryFn: () => api.get<Catalog>("catalog") });
  // Không tự tải lại khi quay về cửa sổ, tránh ghi đè phần đang sửa
  const product = useQuery({ queryKey: ["product", id], queryFn: () => api.get<ProductDetail>(`products/${id}`), enabled: id !== null, refetchOnWindowFocus: false });
  const p = product.data;
  const base = p?.units.find((u) => u.isBase)?.name;

  return (
    <>
      <BackLink href="/products/">Danh sách hàng</BackLink>
      <PageHeader
        title={id ? (p?.name ?? "Đang tải…") : "Thêm mặt hàng"}
        description={p && `Mã ${p.code}, tồn ${quantity(p.onHand)} ${base}${seesCost ? `, giá vốn bình quân ${money(Math.round(p.averageCost))}/${base}` : ""}`}
      />
      <ErrorNote error={product.error ?? catalog.error} />
      {catalog.data && (id === null || p) && (
        <div className="space-y-4">
          <ProductForm key={id ?? "new"} product={p ?? null} catalog={catalog.data} justCreated={params.get("new") === "1"} />
          {p && <PriceEditor key={p.id} product={p} />}
        </div>
      )}
    </>
  );
}
