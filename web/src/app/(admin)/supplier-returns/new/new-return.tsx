"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { type GoodsLine, GoodsLines, goodsTotal, toLineRequest } from "@/components/goods-lines";
import { type MoneyChoice, MoneyChoiceField, moneyShift, moneySource } from "@/components/money-choice";
import { ActionBar, BackLink, Button, ErrorNote, keepEnter, PageHeader, Panel, SelectField, TextField } from "@/components/ui";
import { api, newIdempotencyKey } from "@/lib/api";
import { money } from "@/lib/format";
import { STOCK_KEYS } from "@/lib/refresh";
import type { Supplier } from "@/lib/types";
import { useUnsavedWarning } from "@/lib/unsaved";

export function NewReturn() {
  const router = useRouter();
  const queries = useQueryClient();
  const [key] = useState(newIdempotencyKey);
  const [supplierId, setSupplierId] = useState("");
  const [reason, setReason] = useState("");
  const [method, setMethod] = useState("DebtCredit");
  const [source, setSource] = useState<MoneyChoice>("");
  const [lines, setLines] = useState<GoodsLine[]>([]);
  const suppliers = useQuery({ queryKey: ["suppliers", "active"], queryFn: () => api.get<Supplier[]>("suppliers", { take: 500 }) });
  const supplier = suppliers.data?.find((s) => s.id === supplierId);
  const cash = method === "Cash";

  const save = useMutation({
    mutationFn: () =>
      api.post<{ number: string }>(
        "supplier-returns",
        { supplierId, lines: lines.map(toLineRequest), method, reason, receivedInto: cash ? moneySource(source) : null, shiftId: cash ? moneyShift(source) : null },
        key,
      ),
    onSuccess: ({ number }) => {
      for (const name of ["supplier-returns", ...STOCK_KEYS]) void queries.invalidateQueries({ queryKey: [name] });
      router.push(`/supplier-returns/?saved=${number}`);
    },
  });
  useUnsavedWarning((lines.length > 0 || reason !== "") && !save.isSuccess);

  return (
    <>
      <BackLink href="/supplier-returns/">Danh sách phiếu trả</BackLink>
      <PageHeader title="Lập phiếu trả nhà cung cấp" />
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
            <SelectField
              label="Nhà cung cấp"
              hint={supplier && `Cửa hàng đang nợ ${money(supplier.payable)}`}
              required
              value={supplierId}
              onChange={setSupplierId}
              options={[{ value: "", label: "Chọn nhà cung cấp" }, ...(suppliers.data ?? []).map((s) => ({ value: s.id, label: s.name }))]}
            />
            <TextField label="Lý do trả" required maxLength={300} value={reason} onChange={setReason} />
          </div>
          <ErrorNote error={suppliers.error} />
        </Panel>
        <Panel title="Hàng trả">
          <GoodsLines lines={lines} onChange={setLines} costLabel="Giá trả" />
        </Panel>
        <Panel title={`Nhận lại ${money(goodsTotal(lines))}`}>
          <div className="max-w-md space-y-4">
            <SelectField
              label="Cách nhận lại tiền"
              value={method}
              onChange={setMethod}
              options={[
                { value: "DebtCredit", label: "Trừ vào nợ nhà cung cấp" },
                { value: "Cash", label: "Tiền mặt" },
                { value: "BankTransfer", label: "Chuyển khoản" },
              ]}
            />
            {cash && <MoneyChoiceField legend="Tiền mặt để ở đâu?" incoming value={source} onChange={setSource} />}
          </div>
        </Panel>
        <ActionBar notes={<ErrorNote error={save.error} />}>
          <Button type="submit" disabled={save.isPending || save.isSuccess || lines.length === 0}>
            {save.isPending ? "Đang lưu…" : "Lưu phiếu trả"}
          </Button>
          {lines.length === 0 && <p className="text-muted">Thêm ít nhất một mặt hàng để lưu được.</p>}
        </ActionBar>
      </form>
    </>
  );
}
