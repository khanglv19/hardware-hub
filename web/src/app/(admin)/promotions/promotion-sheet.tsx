"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { X } from "lucide-react";
import { useState } from "react";
import { Button, Checkbox, ErrorNote, MoneyField, SearchBox, SelectField, Sheet, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, parseDecimal, todayIso } from "@/lib/format";
import { useDebounced } from "@/lib/hooks";
import type { Catalog, ProductItem, Promotion, PromotionKind, PromotionProduct } from "@/lib/types";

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
          <TextField label="Từ ngày" type="date" required value={form.startDate} onChange={(startDate) => set({ startDate })} />
          <TextField label="Đến hết ngày" type="date" required min={form.startDate} value={form.endDate} onChange={(endDate) => set({ endDate })} />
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
            <TextField label="Giảm bao nhiêu %" inputMode="decimal" required value={form.percent} onChange={(percent) => set({ percent })} />
          ) : (
            <MoneyField label="Giảm bao nhiêu đồng" required value={form.amount} onChange={(amount) => set({ amount })} />
          )}
        </div>
        <Checkbox label="Đang bật" checked={form.isActive} onChange={(isActive) => set({ isActive })} />

        <fieldset className="space-y-3">
          <legend className="font-medium">Mặt hàng được giảm ({form.products.length})</legend>
          <ProductPicker onAdd={addProducts} />
          {form.products.length > 0 && (
            <ul className="divide-y divide-line rounded border border-line text-sm">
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

        <ErrorNote error={save.error} />
        <Button type="submit" disabled={save.isPending || form.products.length === 0}>
          {save.isPending ? "Đang lưu…" : "Lưu chương trình"}
        </Button>
        {form.products.length === 0 && <p className="text-sm text-muted">Chọn ít nhất một mặt hàng để lưu được.</p>}
      </form>
    </Sheet>
  );
}

function ProductPicker({ onAdd }: { onAdd: (items: PromotionProduct[]) => void }) {
  const [search, setSearch] = useState("");
  const text = useDebounced(search.trim());
  const found = useQuery({ queryKey: ["products", { search: text, take: 8 }], queryFn: () => api.get<ProductItem[]>("products", { search: text, take: 8 }), enabled: text !== "" });
  const catalog = useQuery({ queryKey: ["catalog"], queryFn: () => api.get<Catalog>("catalog") });
  const addCategory = useMutation({ mutationFn: (id: string) => api.get<PromotionProduct[]>(`categories/${id}/products`), onSuccess: onAdd });
  return (
    <div className="space-y-2">
      <SearchBox label="Tìm hàng để thêm" value={search} onChange={setSearch} />
      {text !== "" && found.data && (
        <ul className="rounded border border-line text-sm">
          {found.data.length === 0 && <li className="px-3 py-2 text-muted">Không tìm thấy mặt hàng nào.</li>}
          {found.data.map((p) => (
            <li key={p.id}>
              <button
                type="button"
                className="min-h-10 w-full px-3 py-2 text-left hover:bg-steel-wash"
                onClick={() => {
                  onAdd([{ productId: p.id, code: p.code, name: p.name }]);
                  setSearch("");
                }}
              >
                <span className="text-muted">{p.code}</span> {p.name}
              </button>
            </li>
          ))}
        </ul>
      )}
      <SelectField label="Hoặc thêm cả nhóm hàng" value="" disabled={addCategory.isPending} onChange={(id) => id && addCategory.mutate(id)} options={[{ value: "", label: "Chọn nhóm hàng" }, ...(catalog.data?.categories ?? []).map((c) => ({ value: c.id, label: c.name }))]} />
      <ErrorNote error={found.error ?? addCategory.error} />
    </div>
  );
}
