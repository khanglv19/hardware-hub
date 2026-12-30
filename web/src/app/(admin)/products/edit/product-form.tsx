"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Plus, X } from "lucide-react";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { Button, Checkbox, ErrorNote, Field, inputClass, Panel, SelectField, SuccessNote, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { decimalInput, parseDecimal } from "@/lib/format";
import { useUnsavedWarning } from "@/lib/unsaved";
import type { Catalog, ProductDetail } from "@/lib/types";

interface UnitRow {
  id: string | null;
  name: string;
  factor: string;
}

const toForm = (p: ProductDetail | null) => ({
  code: p?.code ?? "",
  name: p?.name ?? "",
  baseUnit: p?.units.find((u) => u.isBase)?.name ?? "",
  units: (p?.units ?? []).filter((u) => !u.isBase).map((u): UnitRow => ({ id: u.id, name: u.name, factor: String(u.factor).replace(".", ",") })),
  categoryId: p?.categoryId ?? "",
  brandId: p?.brandId ?? "",
  aliases: p?.aliases ?? "",
  specification: p?.specification ?? "",
  minStock: String(p?.minStock ?? 0).replace(".", ","),
  location: p?.location ?? "",
  soldByWeight: p?.soldByWeight ?? false,
  allowCutting: p?.allowCutting ?? false,
  isDiscontinued: p?.isDiscontinued ?? false,
  newBarcodes: "",
});

const orNull = (text: string) => text.trim() || null;

export function ProductForm({ product, catalog, justCreated }: { product: ProductDetail | null; catalog: Catalog; justCreated: boolean }) {
  const router = useRouter();
  const queries = useQueryClient();
  const [saved, setSaved] = useState(() => toForm(product));
  const [form, setForm] = useState(saved);
  const dirty = JSON.stringify(form) !== JSON.stringify(saved);
  useUnsavedWarning(dirty);
  const set = (change: Partial<typeof form>) => setForm((f) => ({ ...f, ...change }));
  const setUnit = (index: number, change: Partial<UnitRow>) => set({ units: form.units.map((u, i) => (i === index ? { ...u, ...change } : u)) });

  const save = useMutation({
    mutationFn: () => {
      const units = form.units.map((u) => ({ id: u.id, name: u.name.trim(), factor: parseDecimal(u.factor) ?? 0 }));
      const barcodes = form.newBarcodes.split(/[\s,;]+/).filter(Boolean);
      const common = {
        name: form.name.trim(),
        aliases: orNull(form.aliases),
        specification: orNull(form.specification),
        categoryId: orNull(form.categoryId),
        brandId: orNull(form.brandId),
        minStock: parseDecimal(form.minStock) ?? 0,
        soldByWeight: form.soldByWeight,
        allowCutting: form.allowCutting,
      };
      if (!product) return api.post<ProductDetail>("products", { ...common, code: form.code, baseUnit: form.baseUnit.trim(), units, prices: [], barcodes });
      const base = product.units.find((u) => u.isBase)!;
      return api.put<ProductDetail>(`products/${product.id}`, {
        ...common,
        location: orNull(form.location),
        isDiscontinued: form.isDiscontinued,
        units: [{ id: base.id, name: base.name, factor: base.factor }, ...units],
        newBarcodes: barcodes,
      });
    },
    onSuccess: (result) => {
      queries.setQueryData(["product", result.id], result);
      void queries.invalidateQueries({ queryKey: ["products"] });
      const next = toForm(result);
      setSaved(next);
      setForm(next);
      if (!product) router.replace(`/products/edit/?id=${result.id}&new=1`);
    },
  });

  return (
    <Panel title="Thông tin hàng">
      <form
        className="space-y-5"
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <TextField label="Tên hàng" className="sm:col-span-2 lg:col-span-3" required maxLength={300} value={form.name} onChange={(name) => set({ name })} />
          <TextField label="Mã hàng" disabled={product !== null} hint={product ? undefined : "Bỏ trống để tự cấp theo nhóm hàng"} value={form.code} onChange={(code) => set({ code })} />
          <CatalogSelect label="Nhóm hàng" path="categories" items={catalog.categories} value={form.categoryId} onChange={(categoryId) => set({ categoryId })} />
          <CatalogSelect label="Thương hiệu" path="brands" items={catalog.brands} value={form.brandId} onChange={(brandId) => set({ brandId })} />
          <TextField label="Tên gọi tắt" className="sm:col-span-2" hint="Để tìm nhanh, cách nhau bằng dấu phẩy: sat 10, phi 10" value={form.aliases} onChange={(aliases) => set({ aliases })} />
          <TextField label="Quy cách" className="sm:col-span-2" value={form.specification} onChange={(specification) => set({ specification })} />
          <TextField label="Tồn tối thiểu" {...decimalInput} hint="Tới mức này thì báo sắp hết" value={form.minStock} onChange={(minStock) => set({ minStock })} />
          {product && <TextField label="Vị trí trong kho" value={form.location} onChange={(location) => set({ location })} />}
        </div>

        <fieldset>
          <legend className="mb-2 font-medium">Đơn vị tính</legend>
          <div className="space-y-2">
            <TextField label="Đơn vị gốc" className="max-w-48" disabled={product !== null} hint={product ? undefined : "Tồn kho tính theo đơn vị này, không đổi được về sau"} required value={form.baseUnit} onChange={(baseUnit) => set({ baseUnit })} />
            {form.units.map((u, index) => (
              <div key={u.id ?? `new-${index}`} className="flex flex-wrap items-center gap-2 text-sm">
                <span>1</span>
                <span className="w-28">
                  <input aria-label="Tên đơn vị" className={inputClass} disabled={u.id !== null} required placeholder="cây" value={u.name} onChange={(e) => setUnit(index, { name: e.target.value })} />
                </span>
                <span>bằng</span>
                <span className="w-28">
                  <input aria-label={`Một ${u.name || "đơn vị"} bằng bao nhiêu ${form.baseUnit || "đơn vị gốc"}`} className={`${inputClass} text-right`} {...decimalInput} required placeholder="7,21" value={u.factor} onChange={(e) => setUnit(index, { factor: e.target.value })} />
                </span>
                <span>{form.baseUnit || "đơn vị gốc"}</span>
                {u.id === null && (
                  <Button kind="quiet" aria-label="Bỏ đơn vị này" onClick={() => set({ units: form.units.filter((_, i) => i !== index) })}>
                    <X aria-hidden className="size-4" />
                  </Button>
                )}
              </div>
            ))}
            <Button kind="quiet" onClick={() => set({ units: [...form.units, { id: null, name: "", factor: "" }] })}>
              <Plus aria-hidden className="size-4" />
              Thêm đơn vị quy đổi
            </Button>
          </div>
        </fieldset>

        <div className="max-w-xl">
          <TextField label="Thêm mã vạch" hint={product && product.barcodes.length > 0 ? `Đang có: ${product.barcodes.join(", ")}` : "Nhiều mã thì cách nhau bằng dấu phẩy"} value={form.newBarcodes} onChange={(newBarcodes) => set({ newBarcodes })} />
        </div>
        <div className="flex flex-wrap gap-x-6">
          <Checkbox label="Bán theo cân" checked={form.soldByWeight} onChange={(soldByWeight) => set({ soldByWeight })} />
          <Checkbox label="Cho cắt lẻ" checked={form.allowCutting} onChange={(allowCutting) => set({ allowCutting })} />
          {product && <Checkbox label="Ngừng bán" checked={form.isDiscontinued} onChange={(isDiscontinued) => set({ isDiscontinued })} />}
        </div>

        <ErrorNote error={save.error} />
        <SuccessNote>{!dirty && (save.isSuccess ? "Đã lưu thông tin hàng." : justCreated && "Đã thêm mặt hàng. Đặt giá bán ở bên dưới để quầy bán được.")}</SuccessNote>
        <Button type="submit" disabled={!dirty || save.isPending}>
          {save.isPending ? "Đang lưu…" : product ? "Lưu thông tin" : "Thêm mặt hàng"}
        </Button>
      </form>
    </Panel>
  );
}

/** Danh sách chọn kèm ô thêm nhanh nhóm hàng hoặc thương hiệu mới ngay tại chỗ. */
function CatalogSelect({ label, path, items, value, onChange }: { label: string; path: "categories" | "brands"; items: { id: string; name: string }[]; value: string; onChange: (id: string) => void }) {
  const queries = useQueryClient();
  const [name, setName] = useState<string | null>(null);
  const add = useMutation({
    mutationFn: () => api.post<{ id: string }>(path, { name }),
    onSuccess: async ({ id }) => {
      await queries.invalidateQueries({ queryKey: ["catalog"] });
      onChange(id);
      setName(null);
    },
  });
  if (name === null) {
    return (
      <div className="sm:col-span-1 lg:col-span-2">
        <div className="flex items-end gap-2">
          <SelectField label={label} className="min-w-0 flex-1" value={value} onChange={onChange} options={[{ value: "", label: "Chưa chọn" }, ...items.map((i) => ({ value: i.id, label: i.name }))]} />
          <Button kind="secondary" aria-label={`Thêm ${label.toLowerCase()} mới`} onClick={() => setName("")}>
            <Plus aria-hidden className="size-4" />
          </Button>
        </div>
      </div>
    );
  }
  return (
    <div className="space-y-2 sm:col-span-1 lg:col-span-2">
      <Field label={`${label} mới`}>
        {(id) => (
          <div className="flex gap-2">
            <input
              id={id}
              autoFocus
              className={inputClass}
              value={name}
              onChange={(e) => setName(e.target.value)}
              onKeyDown={(e) => {
                if (e.key !== "Enter") return;
                e.preventDefault();
                if (name.trim()) add.mutate();
              }}
            />
            <Button disabled={!name.trim() || add.isPending} onClick={() => add.mutate()}>
              Thêm
            </Button>
            <Button kind="secondary" onClick={() => setName(null)}>
              Bỏ
            </Button>
          </div>
        )}
      </Field>
      <ErrorNote error={add.error} />
    </div>
  );
}
