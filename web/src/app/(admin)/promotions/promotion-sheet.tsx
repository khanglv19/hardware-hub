"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { X } from "lucide-react";
import { useState } from "react";
import { DateInput } from "@/components/date-field";
import { ProductFinder } from "@/components/product-finder";
import { ActionBar, Button, Checkbox, ErrorNote, Field, MoneyField, SelectField, Sheet, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { decimalInput, addDays, parseDecimal, todayIso } from "@/lib/format";
import type { Catalog, Promotion, PromotionKind, PromotionProduct } from "@/lib/types";

export function PromotionSheet({ promotion, onClose, onSaved }: { promotion: Promotion | null; onClose: () => void; onSaved: (name: string) => void }) {
  const queries = useQueryClient();
  const [initial] = useState(() => ({
    name: promotion?.name ?? "",
    startDate: promotion?.startDate ?? todayIso(),
    endDate: promotion?.endDate ?? addDays(todayIso(), 7),
    kind: promotion?.kind ?? ("Percent" as PromotionKind),
    percent: promotion?.kind === "Percent" ? String(promotion.value).replace(".", ",") : "",
    amount: promotion?.kind === "AmountPerBaseUnit" ? promotion.value : (null as number | null),
    isActive: promotion?.isActive ?? true,
    products: promotion?.products ?? ([] as PromotionProduct[]),
  }));
  const [form, setForm] = useState(initial);
  const set = (change: Partial<typeof form>) => setForm((f) => ({ ...f, ...change }));
  const addProducts = (items: PromotionProduct[]) =>
    setForm((f) => ({ ...f, products: [...f.products, ...items.filter((i) => !f.products.some((p) => p.productId === i.productId))] }));

  const save = useMutation({
    mutationFn: () => {
      const { name, startDate, endDate, kind, isActive } = form;
      const body = { name: name.trim(), startDate, endDate, kind, isActive, value: (kind === "Percent" ? parseDecimal(form.percent) : form.amount) ?? 0, productIds: form.products.map((p) => p.productId) };
      return promotion ? api.put(`promotions/${promotion.id}`, body) : api.post("promotions", body);
    },
    onSuccess: async () => {
      await queries.invalidateQueries({ queryKey: ["promotions"] });
      onSaved(form.name.trim());
    },
  });

  return (
    <Sheet title={promotion ? "Sửa chương trình" : "Thêm chương trình"} dirty={form !== initial && !save.isSuccess} onClose={onClose}>
      <form
        className="space-y-4"
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        <TextField label="Tên chương trình" required maxLength={200} value={form.name} onChange={(name) => set({ name })} />
        <div className="grid grid-cols-2 gap-4">
          <Field label="Từ ngày">{(id) => <DateInput id={id} required value={form.startDate} onChange={(startDate) => set({ startDate })} />}</Field>
          <Field label="Đến hết ngày">{(id) => <DateInput id={id} required min={form.startDate} value={form.endDate} onChange={(endDate) => set({ endDate })} />}</Field>
        </div>
        <div className="grid grid-cols-2 gap-4">
          <SelectField
            label="Cách giảm"
            value={form.kind}
            onChange={(kind) => set({ kind: kind as PromotionKind })}
            options={[
              { value: "Percent", label: "Theo phần trăm" },
              { value: "AmountPerBaseUnit", label: "Số tiền mỗi đơn vị gốc" },
            ]}
          />
          {form.kind === "Percent" ? (
            <TextField label="Giảm bao nhiêu %" {...decimalInput} required value={form.percent} onChange={(percent) => set({ percent })} />
          ) : (
            <MoneyField label="Giảm bao nhiêu đồng" required value={form.amount} onChange={(amount) => set({ amount })} />
          )}
        </div>
        <Checkbox label="Đang bật" checked={form.isActive} onChange={(isActive) => set({ isActive })} />

        <fieldset className="space-y-3">
          <legend className="font-medium">Mặt hàng được giảm ({form.products.length})</legend>
          <ProductPicker onAdd={addProducts} />
          {form.products.length > 0 && (
            <ul className="divide-y divide-line rounded-xl border border-line text-sm">
              {form.products.map((p) => (
                <li key={p.productId} className="flex items-center justify-between gap-2 py-1 pl-3">
                  <span>
                    <span className="text-muted">{p.code}</span> {p.name}
                  </span>
                  <Button kind="quiet" aria-label={`Bỏ ${p.name}`} onClick={() => set({ products: form.products.filter((x) => x.productId !== p.productId) })}>
                    <X aria-hidden className="size-4" />
                  </Button>
                </li>
              ))}
            </ul>
          )}
        </fieldset>

        <ActionBar notes={<ErrorNote error={save.error} />}>
          <Button type="submit" disabled={save.isPending || form.products.length === 0}>
            {save.isPending ? "Đang lưu…" : "Lưu chương trình"}
          </Button>
          {form.products.length === 0 && <p className="text-muted">Chọn ít nhất một mặt hàng để lưu được.</p>}
        </ActionBar>
      </form>
    </Sheet>
  );
}

function ProductPicker({ onAdd }: { onAdd: (items: PromotionProduct[]) => void }) {
  const catalog = useQuery({ queryKey: ["catalog"], queryFn: () => api.get<Catalog>("catalog") });
  const addCategory = useMutation({ mutationFn: (id: string) => api.get<PromotionProduct[]>(`categories/${id}/products`), onSuccess: onAdd });
  return (
    <div className="space-y-2">
      <ProductFinder onPick={(p) => onAdd([{ productId: p.id, code: p.code, name: p.name }])} />
      <SelectField label="Hoặc thêm cả nhóm hàng" value="" disabled={addCategory.isPending} onChange={(id) => id && addCategory.mutate(id)} options={[{ value: "", label: "Chọn nhóm hàng" }, ...(catalog.data?.categories ?? []).map((c) => ({ value: c.id, label: c.name }))]} />
      <ErrorNote error={addCategory.error} />
    </div>
  );
}
