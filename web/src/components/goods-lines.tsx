import { X } from "lucide-react";
import { useState } from "react";
import { api, errorMessage } from "@/lib/api";
import { decimalInput, money, parseDecimal, quantity } from "@/lib/format";
import type { ProductItem } from "@/lib/types";
import { ProductFinder } from "./product-finder";
import { Button, ErrorNote, MoneyField, SelectField, TextField } from "./ui";

export interface GoodsLine {
  product: ProductItem;
  unitId: string;
  quantity: string;
  cost: number | null;
  /** Số cân thực tế theo đơn vị gốc khi lệch barem; để trống là theo barem. */
  actual: string;
}

const unitOf = (line: GoodsLine) => line.product.units.find((u) => u.id === line.unitId);
export const lineAmount = (line: GoodsLine) => Math.round((parseDecimal(line.quantity) ?? 0) * (line.cost ?? 0));
export const goodsTotal = (lines: GoodsLine[]) => lines.reduce((sum, l) => sum + lineAmount(l), 0);

export const toLineRequest = (line: GoodsLine) => ({
  productId: line.product.id,
  productUnitId: line.unitId,
  quantity: parseDecimal(line.quantity) ?? 0,
  unitCost: line.cost ?? 0,
  actualBaseQuantity: parseDecimal(line.actual),
});

const lastCost = async (unitId: string) => (await api.get<{ cost: number | null }>(`product-units/${unitId}/last-cost`)).cost;

/** Các dòng hàng nhập hoặc trả nhà cung cấp. Giá điền sẵn theo lần nhập gần nhất, sửa được. */
export function GoodsLines({ lines, onChange, costLabel, weighing }: { lines: GoodsLine[]; onChange: (update: (lines: GoodsLine[]) => GoodsLine[]) => void; costLabel: string; weighing?: boolean }) {
  const [problem, setProblem] = useState("");
  const update = (productId: string, change: Partial<GoodsLine>) => onChange((all) => all.map((l) => (l.product.id === productId ? { ...l, ...change } : l)));
  const fillCost = async (productId: string, unitId: string) => {
    try {
      const cost = await lastCost(unitId);
      setProblem("");
      // Đang chờ mà người dùng đã đổi đơn vị hoặc tự gõ giá thì giữ phần của họ
      onChange((all) => all.map((l) => (l.product.id === productId && l.unitId === unitId && l.cost === null ? { ...l, cost } : l)));
    } catch (error) {
      setProblem(errorMessage(error));
    }
  };
  const add = (product: ProductItem) => {
    if (lines.some((l) => l.product.id === product.id)) {
      setProblem(`${product.name} đã có trong phiếu.`);
      return;
    }
    const unit = product.units.find((u) => u.isBase) ?? product.units[0];
    onChange((all) => [...all, { product, unitId: unit.id, quantity: "1", cost: null, actual: "" }]);
    void fillCost(product.id, unit.id);
  };

  return (
    <div className="space-y-3">
      <ProductFinder onPick={add} />
      <ErrorNote error={problem} />
      {lines.length > 0 && (
        <ul className="divide-y divide-line border-y border-line">
          {lines.map((line) => {
            const { product } = line;
            const unit = unitOf(line);
            const inBase = unit && !unit.isBase ? (parseDecimal(line.quantity) ?? 0) * unit.factor : null;
            return (
              <li key={product.id} className="py-3">
                <div role="group" aria-label={product.name}>
                  <div className="mb-2 flex items-start justify-between gap-2">
                    <p className="text-sm">
                      <span className="font-medium">{product.name}</span> <span className="text-muted">{product.code}</span>
                    </p>
                    <Button kind="quiet" aria-label={`Bỏ ${product.name}`} onClick={() => onChange((all) => all.filter((l) => l !== line))}>
                      <X aria-hidden className="size-4" />
                    </Button>
                  </div>
                  <div className="grid grid-cols-2 items-start gap-3 sm:grid-cols-4">
                    <TextField label="Số lượng" {...decimalInput} required value={line.quantity} onChange={(v) => update(product.id, { quantity: v })} />
                    <SelectField
                      label="Đơn vị"
                      value={line.unitId}
                      onChange={(unitId) => {
                        update(product.id, { unitId, cost: null, actual: "" });
                        void fillCost(product.id, unitId);
                      }}
                      options={product.units.map((u) => ({ value: u.id, label: u.name }))}
                    />
                    <MoneyField label={costLabel} required value={line.cost} onChange={(cost) => update(product.id, { cost })} />
                    <p className="text-right text-sm">
                      <span className="mb-1 block font-medium">Thành tiền</span>
                      <span className="flex min-h-10 items-center justify-end tabular-nums">{money(lineAmount(line))}</span>
                    </p>
                    {inBase !== null &&
                      (weighing ? (
                        <TextField
                          className="col-span-2"
                          label={`Số ${product.baseUnit} thực tế`}
                          hint={`Để trống thì lấy ${quantity(inBase)} ${product.baseUnit} theo quy đổi`}
                          {...decimalInput}
                          value={line.actual}
                          onChange={(actual) => update(product.id, { actual })}
                        />
                      ) : (
                        <p className="col-span-2 text-sm text-muted">
                          Bằng {quantity(inBase)} {product.baseUnit}
                        </p>
                      ))}
                  </div>
                </div>
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}
