"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { Button, Checkbox, ErrorNote, MoneyField, PageHeader, Panel, SelectField, SuccessNote, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { decimalInput, money, parseDecimal, tierName, TIERS } from "@/lib/format";
import type { Catalog, PriceChangePreview, PriceTier } from "@/lib/types";
import { useUnsavedWarning } from "@/lib/unsaved";

const all = { value: "", label: "Tất cả" };

export function BulkPrices() {
  const queries = useQueryClient();
  const catalog = useQuery({ queryKey: ["catalog"], queryFn: () => api.get<Catalog>("catalog") });
  const [categoryId, setCategoryId] = useState("");
  const [brandId, setBrandId] = useState("");
  const [text, setText] = useState("");
  const [tiers, setTiers] = useState<PriceTier[]>(TIERS.map((t) => t.value));
  const [byPercent, setByPercent] = useState(true);
  const [percent, setPercent] = useState("");
  const [amount, setAmount] = useState<number | null>(null);
  const [roundTo, setRoundTo] = useState("100");
  const [reason, setReason] = useState("");

  const preview = useMutation({
    mutationFn: () =>
      api.post<PriceChangePreview[]>("bulk-price-changes/preview", {
        categoryId: categoryId || null,
        brandId: brandId || null,
        text: text.trim() || null,
        tiers,
        amountPerBaseUnit: byPercent ? null : (amount ?? 0),
        percent: byPercent ? (parseDecimal(percent) ?? 0) : null,
        roundTo: Number(roundTo),
      }),
  });
  const rows = preview.data;
  const changes = rows?.filter((r) => r.newPrice !== r.oldPrice) ?? [];
  useUnsavedWarning(changes.length > 0);

  const apply = useMutation({
    mutationFn: () => api.post<{ changed: number }>("bulk-price-changes", { rows: changes, reason }),
    onSuccess: () => {
      preview.reset();
      setReason("");
      for (const key of ["products", "product", "price-history"]) void queries.invalidateQueries({ queryKey: [key] });
    },
  });
  // Đổi điều kiện thì bản xem trước không còn đúng nữa
  const change = <T,>(set: (value: T) => void) => (value: T) => {
    set(value);
    preview.reset();
    apply.reset();
  };

  return (
    <>
      <PageHeader title="Đổi giá hàng loạt" description="Chọn hàng, xem trước giá mới, rồi mới áp dụng. Giá cũ vẫn được giữ trong lịch sử giá." />
      <div className="space-y-4">
        <Panel title="Chọn hàng và mức đổi">
          <form
            className="space-y-4"
            onSubmit={(e) => {
              e.preventDefault();
              apply.reset();
              preview.mutate();
            }}
          >
            <div className="grid gap-4 sm:grid-cols-3">
              <SelectField label="Nhóm hàng" value={categoryId} onChange={change(setCategoryId)} options={[all, ...(catalog.data?.categories ?? []).map((c) => ({ value: c.id, label: c.name }))]} />
              <SelectField label="Thương hiệu" value={brandId} onChange={change(setBrandId)} options={[all, ...(catalog.data?.brands ?? []).map((b) => ({ value: b.id, label: b.name }))]} />
              <TextField label="Tên hàng có chữ" value={text} onChange={change(setText)} />
              <SelectField
                label="Cách đổi"
                value={byPercent ? "percent" : "amount"}
                onChange={change((v: string) => setByPercent(v === "percent"))}
                options={[
                  { value: "percent", label: "Theo phần trăm" },
                  { value: "amount", label: "Theo số tiền mỗi đơn vị gốc" },
                ]}
              />
              {byPercent ? (
                <TextField label="Tăng bao nhiêu %" hint="Giảm giá thì gõ dấu trừ ở trước: -5" {...decimalInput} inputMode="text" required value={percent} onChange={change(setPercent)} />
              ) : (
                <MoneyField label="Tăng bao nhiêu đồng" hint="Ví dụ 200 là tăng 200đ mỗi kg. Giảm giá thì gõ dấu trừ ở trước" required allowNegative value={amount} onChange={change(setAmount)} />
              )}
              <SelectField label="Làm tròn giá mới" value={roundTo} onChange={change(setRoundTo)} options={[{ value: "100", label: "Đến 100đ" }, { value: "500", label: "Đến 500đ" }, { value: "1000", label: "Đến 1.000đ" }]} />
            </div>
            <fieldset>
              <legend className="text-sm font-medium">Đổi giá của</legend>
              <div className="flex flex-wrap gap-x-6">
                {TIERS.map((t) => (
                  <Checkbox key={t.value} label={t.label} checked={tiers.includes(t.value)} onChange={change((on: boolean) => setTiers(on ? [...tiers, t.value] : tiers.filter((x) => x !== t.value)))} />
                ))}
              </div>
            </fieldset>
            <ErrorNote error={preview.error ?? catalog.error} />
            <SuccessNote>{apply.data && `Đã đổi ${apply.data.changed} mức giá.`}</SuccessNote>
            <Button type="submit" kind={rows ? "secondary" : "primary"} disabled={preview.isPending || tiers.length === 0}>
              {preview.isPending ? "Đang tính…" : "Xem trước giá mới"}
            </Button>
          </form>
        </Panel>
        {rows && (
          <Panel title={`${changes.length} mức giá sẽ đổi`}>
            {changes.length > 0 && (
              <form
                className="mb-5 space-y-3"
                onSubmit={(e) => {
                  e.preventDefault();
                  apply.mutate();
                }}
              >
                <TextField label="Lý do đổi giá" className="max-w-xl" hint="Ví dụ: nhà máy tăng 200đ/kg" required maxLength={300} value={reason} onChange={setReason} />
                <ErrorNote error={apply.error} />
                <Button type="submit" disabled={apply.isPending}>
                  {apply.isPending ? "Đang áp dụng…" : `Áp dụng ${changes.length} mức giá`}
                </Button>
              </form>
            )}
            <DataTable<PriceChangePreview>
              label="Xem trước giá mới"
              rows={rows}
              rowKey={(r) => `${r.productUnitId}${r.tier}`}
              empty="Không có mức giá nào khớp với lựa chọn trên."
              columns={[
                { header: "Mã", hideBelow: "md", cell: (r) => r.productCode },
                { header: "Tên hàng", wrap: true, cell: (r) => r.productName },
                { header: "Nhóm giá", cell: (r) => `${tierName(r.tier)}, ${r.unitName}` },
                { header: "Giá cũ", right: true, hideBelow: "sm", cell: (r) => money(r.oldPrice) },
                { header: "Giá mới", right: true, cell: (r) => <span className={r.newPrice === r.oldPrice ? "text-muted" : "font-semibold"}>{money(r.newPrice)}</span> },
              ]}
            />
          </Panel>
        )}
      </div>
    </>
  );
}
