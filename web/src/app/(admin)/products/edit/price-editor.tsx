"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { Button, ErrorNote, MoneyInput, Panel, SuccessNote, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { dateTime, money, quantity, tierName, TIERS } from "@/lib/format";
import { useCan } from "@/lib/session";
import type { PriceHistory, PriceTier, ProductDetail } from "@/lib/types";
import { useUnsavedWarning } from "@/lib/unsaved";

type Prices = Record<string, number | null>;
const cell = (unitId: string, tier: PriceTier) => `${unitId}|${tier}`;

export function PriceEditor({ product }: { product: ProductDetail }) {
  const queries = useQueryClient();
  const canChange = useCan()("ChangePrices");
  const [saved, setSaved] = useState<Prices>(() => Object.fromEntries(product.prices.map((p) => [cell(p.productUnitId, p.tier), p.price])));
  const [prices, setPrices] = useState(saved);
  const [reason, setReason] = useState("");
  const history = useQuery({ queryKey: ["price-history", product.id], queryFn: () => api.get<PriceHistory[]>(`products/${product.id}/price-history`) });

  const counterPrices = new Map(product.prices.map((p) => [cell(p.productUnitId, p.tier), p]));
  /** Giá đã lưu mà quầy làm tròn khác đi thì ghi ra, để người đặt giá không bất ngờ. */
  const roundedNote = (key: string) => {
    const p = counterPrices.get(key);
    return p && prices[key] === p.price && p.counterPrice !== p.price ? `Quầy bán ${money(p.counterPrice)}` : null;
  };

  const changed = Object.entries(prices).filter(([key, price]) => price !== null && price !== saved[key]);
  // Giá đã đặt thì chỉ đổi được, không bỏ trống được: máy chủ giữ giá cũ
  const cleared = Object.entries(saved).some(([key, price]) => price !== null && prices[key] === null);
  useUnsavedWarning(changed.length > 0);

  const save = useMutation({
    mutationFn: () =>
      api.put<{ changed: number }>(`products/${product.id}/prices`, {
        reason: reason.trim() || null,
        prices: changed.map(([key, price]) => {
          const [productUnitId, tier] = key.split("|");
          return { productUnitId, tier, price };
        }),
      }),
    onSuccess: () => {
      setSaved(prices);
      setReason("");
      for (const queryKey of [["price-history", product.id], ["products"], ["product", product.id]]) void queries.invalidateQueries({ queryKey });
    },
  });

  return (
    <>
      <Panel title="Giá bán">
        <form
          className="space-y-4"
          onSubmit={(e) => {
            e.preventDefault();
            save.mutate();
          }}
        >
          <p className="text-sm text-muted">Bỏ trống giá thợ, nhà thầu hay đại lý thì các khách đó mua theo giá lẻ. Lưu xong là quầy tính theo giá mới, có làm tròn để không ra số lẻ.</p>
          <div className="space-y-4">
            {product.units.map((u) => (
              <fieldset key={u.id}>
                <legend className="mb-1 text-sm font-medium">
                  Mỗi {u.name}
                  {!u.isBase && ` (${quantity(u.factor)} ${product.units.find((b) => b.isBase)?.name})`}
                </legend>
                <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
                  {TIERS.map((t) => (
                    <label key={t.value} className="text-sm">
                      <span className="mb-1 block text-muted">{t.label}</span>
                      <MoneyInput disabled={!canChange} value={prices[cell(u.id, t.value)] ?? null} onChange={(price) => setPrices((p) => ({ ...p, [cell(u.id, t.value)]: price }))} />
                      {roundedNote(cell(u.id, t.value)) && <span className="mt-1 block text-muted">{roundedNote(cell(u.id, t.value))}</span>}
                    </label>
                  ))}
                </div>
              </fieldset>
            ))}
          </div>
          {canChange && (
            <>
              <TextField label="Lý do đổi giá" className="max-w-xl" hint="Hiện trong lịch sử giá" maxLength={300} value={reason} onChange={setReason} />
              <ErrorNote error={cleared ? "Không bỏ trống được giá đã đặt. Hãy nhập giá mới hoặc để lại giá cũ." : save.error} />
              <SuccessNote>{save.isSuccess && changed.length === 0 && "Đã lưu giá bán."}</SuccessNote>
              <Button type="submit" disabled={changed.length === 0 || cleared || save.isPending}>
                {save.isPending ? "Đang lưu…" : changed.length > 0 ? `Lưu ${changed.length} mức giá` : "Lưu giá"}
              </Button>
            </>
          )}
        </form>
      </Panel>
      <Panel title="Lịch sử giá">
        <DataTable<PriceHistory>
          label="Lịch sử giá"
          rows={history.data}
          error={history.error}
          rowKey={(_, index) => String(index)}
          empty="Chưa đặt giá lần nào."
          columns={[
            { header: "Từ lúc", cell: (h) => dateTime(h.effectiveFrom) },
            { header: "Giá", right: true, cell: (h) => `${money(h.price)}/${h.unitName}` },
            { header: "Áp dụng cho", cell: (h) => h.customerName ?? tierName(h.tier) },
            { header: "Người đổi", hideBelow: "sm", cell: (h) => h.changedBy },
            { header: "Lý do", hideBelow: "md", wrap: true, cell: (h) => h.reason },
          ]}
        />
      </Panel>
    </>
  );
}
