"use client";

import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { ErrorNote, PageHeader } from "@/components/ui";
import { api } from "@/lib/api";
import { money, quantity } from "@/lib/format";
import { useCan } from "@/lib/session";
import type { Catalog, ProductDetail } from "@/lib/types";
import { confirmLeave } from "@/lib/unsaved";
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
      <Link href="/products/" onClick={(e) => !confirmLeave() && e.preventDefault()} className="mb-3 inline-flex items-center gap-1 text-sm text-steel underline-offset-4 hover:underline">
        <ArrowLeft aria-hidden className="size-4" />
        Danh sách hàng
      </Link>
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
