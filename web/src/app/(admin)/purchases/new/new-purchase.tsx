"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { type GoodsLine, GoodsLines, goodsTotal, toLineRequest } from "@/components/goods-lines";
import { type MoneyChoice, MoneyChoiceField, moneyMethod, moneyShift, moneySource } from "@/components/money-choice";
import { ActionBar, BackLink, Button, DetailRow, ErrorNote, keepEnter, MoneyField, PageHeader, Panel, SelectField, TextField } from "@/components/ui";
import { api, newIdempotencyKey } from "@/lib/api";
import { money } from "@/lib/format";
import { STOCK_KEYS } from "@/lib/refresh";
import type { Supplier } from "@/lib/types";
import { useUnsavedWarning } from "@/lib/unsaved";

export function NewPurchase() {
  const router = useRouter();
  const queries = useQueryClient();
  const [key] = useState(newIdempotencyKey);
  const [supplierId, setSupplierId] = useState("");
  const [reference, setReference] = useState("");
  const [lines, setLines] = useState<GoodsLine[]>([]);
  const [freight, setFreight] = useState<number | null>(null);
  const [paid, setPaid] = useState<number | null>(null);
  const [source, setSource] = useState<MoneyChoice>("");
  const suppliers = useQuery({ queryKey: ["suppliers", "active"], queryFn: () => api.get<Supplier[]>("suppliers", { take: 500 }) });
  const goods = goodsTotal(lines);
  const total = goods + (freight ?? 0);
  const paying = (paid ?? 0) > 0;

  const save = useMutation({
    mutationFn: () =>
      api.post<{ number: string }>(
        "purchases",
        {
          supplierId,
          lines: lines.map(toLineRequest),
          freightCost: freight ?? 0,
          supplierReference: reference.trim() || null,
          paidAmount: paid ?? 0,
          method: paying ? moneyMethod(source) : null,
          paidFrom: paying ? moneySource(source) : null,
          shiftId: paying ? moneyShift(source) : null,
        },
        key,
      ),
    onSuccess: ({ number }) => {
      for (const name of ["purchases", ...STOCK_KEYS]) void queries.invalidateQueries({ queryKey: [name] });
      router.push(`/purchases/?saved=${number}`);
    },
  });
  useUnsavedWarning((lines.length > 0 || reference !== "") && !save.isSuccess);

  return (
    <>
      <BackLink href="/purchases/">Danh sách phiếu nhập</BackLink>
      <PageHeader title="Lập phiếu nhập" description="Phiếu đã lưu thì không sửa được. Nhập nhầm thì lập phiếu trả nhà cung cấp." />
      <form
        className="space-y-4"
        onKeyDown={keepEnter}
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        <Panel>
          <div className="grid gap-4 sm:grid-cols-2">
            <SelectField label="Nhà cung cấp" required value={supplierId} onChange={setSupplierId} options={[{ value: "", label: "Chọn nhà cung cấp" }, ...(suppliers.data ?? []).map((s) => ({ value: s.id, label: s.name }))]} />
            <TextField label="Số phiếu giao hàng của nhà cung cấp" hint="Không bắt buộc" maxLength={50} value={reference} onChange={setReference} />
          </div>
          <ErrorNote error={suppliers.error} />
        </Panel>
        <Panel title="Hàng nhập">
          <GoodsLines lines={lines} onChange={setLines} costLabel="Giá nhập" weighing />
        </Panel>
        <Panel title="Thanh toán">
          <div className="grid gap-6 md:grid-cols-2">
            <div className="space-y-4">
              <MoneyField label="Phí vận chuyển" hint="Được chia vào giá vốn của từng mặt hàng" value={freight} onChange={setFreight} />
              <div>
                <MoneyField label="Trả ngay" hint="Để trống thì ghi nợ hết" value={paid} onChange={setPaid} />
                <Button kind="quiet" disabled={total === 0} onClick={() => setPaid(total)}>
                  Trả đủ {money(total)}
                </Button>
              </div>
              {paying && <MoneyChoiceField legend="Trả bằng gì?" transfer value={source} onChange={setSource} />}
            </div>
            <dl className="text-sm">
              <DetailRow label="Tiền hàng">{money(goods)}</DetailRow>
              <DetailRow label="Phí vận chuyển">{money(freight ?? 0)}</DetailRow>
              <DetailRow label="Tổng phiếu nhập" strong>
                {money(total)}
              </DetailRow>
              <DetailRow label="Trả ngay">{money(paid ?? 0)}</DetailRow>
              <DetailRow label="Ghi nợ">{money(Math.max(0, total - (paid ?? 0)))}</DetailRow>
            </dl>
          </div>
        </Panel>
        <ActionBar notes={<ErrorNote error={save.error} />}>
          <Button type="submit" disabled={save.isPending || save.isSuccess || lines.length === 0}>
            {save.isPending ? "Đang lưu…" : "Lưu và nhập kho"}
          </Button>
          {lines.length === 0 ? (
            <p className="text-muted">Thêm ít nhất một mặt hàng để lưu được.</p>
          ) : (
            <p>
              {lines.length} mặt hàng, tổng <span className="font-semibold tabular-nums">{money(total)}</span>
            </p>
          )}
        </ActionBar>
      </form>
    </>
  );
}
