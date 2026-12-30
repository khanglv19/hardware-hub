"use client";

import { keepPreviousData, useMutation, useQuery } from "@tanstack/react-query";
import { Download, Plus } from "lucide-react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { DataTable, RowButton } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { Button, buttonClass, DetailRow, ErrorNote, inputClass, PageHeader, Panel, Sheet, SuccessNote } from "@/components/ui";
import { api } from "@/lib/api";
import { addDays, dateTime, methodName, money, moneyOrDash, quantity, todayIso } from "@/lib/format";
import type { PurchaseDetail, PurchaseListItem, Supplier } from "@/lib/types";

const LIMIT = 500;

export function Purchases() {
  const saved = useSearchParams().get("saved");
  const [range, setRange] = useState(() => ({ from: addDays(todayIso(), -29), to: todayIso() }));
  const [supplierId, setSupplierId] = useState("");
  const [openId, setOpenId] = useState<string | null>(null);
  const suppliers = useQuery({ queryKey: ["suppliers", "all"], queryFn: () => api.get<Supplier[]>("suppliers", { includeInactive: true, take: 500 }) });
  const filter = { ...range, supplierId };
  const purchases = useQuery({ queryKey: ["purchases", filter], queryFn: () => api.get<PurchaseListItem[]>("purchases", filter), placeholderData: keepPreviousData });
  const sum = (pick: (p: PurchaseListItem) => number) => money(purchases.data?.reduce((n, p) => n + pick(p), 0) ?? 0);

  return (
    <>
      <PageHeader title="Nhập hàng" description="Lưu phiếu nhập là hàng vào kho ngay, giá vốn và tiền nợ nhà cung cấp cập nhật theo.">
        <Link href="/purchases/new/" className={buttonClass()}>
          <Plus aria-hidden className="size-4" />
          Lập phiếu nhập
        </Link>
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <DateRange value={range} onChange={setRange} />
        <select aria-label="Nhà cung cấp" className={`${inputClass} sm:w-auto`} value={supplierId} onChange={(e) => setSupplierId(e.target.value)}>
          <option value="">Mọi nhà cung cấp</option>
          {suppliers.data?.map((s) => (
            <option key={s.id} value={s.id}>
              {s.name}
            </option>
          ))}
        </select>
      </div>
      <div className="space-y-4">
        <SuccessNote>{saved && `Đã nhập kho phiếu ${saved}.`}</SuccessNote>
        <Panel>
          {purchases.data && purchases.data.length > 0 && (
            <p className="mb-3 text-sm text-muted">
              {purchases.data.length} phiếu, tổng {sum((p) => p.total)}, trả ngay {sum((p) => p.paid)}, ghi nợ {sum((p) => p.payable)}
            </p>
          )}
          {purchases.data?.length === LIMIT && <p className="mb-3 text-sm text-oxide">Chỉ hiện {LIMIT} phiếu mới nhất. Hãy chọn khoảng ngày ngắn hơn để xem hết.</p>}
          <DataTable<PurchaseListItem>
            label="Danh sách phiếu nhập"
            rows={purchases.data}
            error={purchases.error}
            busy={purchases.isPlaceholderData}
            rowKey={(p) => p.id}
            empty="Không có phiếu nhập nào trong khoảng này."
            columns={[
              { header: "Số phiếu", cell: (p) => (
                <>
                  <RowButton onClick={() => setOpenId(p.id)}>{p.number}</RowButton>
                  <span className="block text-muted sm:hidden">{dateTime(p.receivedAt)}</span>
                </>
              ) },
              { header: "Lúc", hideBelow: "sm", cell: (p) => dateTime(p.receivedAt) },
              { header: "Nhà cung cấp", wrap: true, cell: (p) => p.supplierName },
              { header: "Số phiếu giao", hideBelow: "lg", cell: (p) => p.supplierReference },
              { header: "Tổng tiền", right: true, cell: (p) => <span className="font-medium">{money(p.total)}</span> },
              { header: "Trả ngay", right: true, hideBelow: "md", cell: (p) => moneyOrDash(p.paid) },
              { header: "Ghi nợ", right: true, hideBelow: "md", cell: (p) => moneyOrDash(p.payable) },
            ]}
          />
        </Panel>
      </div>
      {openId && <PurchaseSheet id={openId} onClose={() => setOpenId(null)} />}
    </>
  );
}

function PurchaseSheet({ id, onClose }: { id: string; onClose: () => void }) {
  const purchase = useQuery({ queryKey: ["purchase", id], queryFn: () => api.get<PurchaseDetail>(`purchases/${id}`) });
  const pdf = useMutation({ mutationFn: () => api.download(`purchases/${id}/pdf`) });
  const p = purchase.data;
  return (
    <Sheet title={p ? `Phiếu nhập ${p.number}` : "Phiếu nhập"} onClose={onClose}>
      <ErrorNote error={purchase.error} />
      {p && (
        <div className="space-y-5 text-sm">
          <dl>
            <DetailRow label="Nhập lúc">{dateTime(p.receivedAt)}</DetailRow>
            <DetailRow label="Người lập">{p.createdByName}</DetailRow>
            <DetailRow label="Nhà cung cấp">
              {p.supplierName}
              {p.supplierPhone && `, ${p.supplierPhone}`}
            </DetailRow>
            {p.supplierReference && <DetailRow label="Số phiếu giao">{p.supplierReference}</DetailRow>}
          </dl>
          <ul className="divide-y divide-line border-y border-line">
            {p.lines.map((l, index) => (
              <li key={index} className="flex justify-between gap-4 py-2">
                <div>
                  <p>{l.productName}</p>
                  <p className="text-muted tabular-nums">
                    {quantity(l.quantity)} {l.unitName} × {money(l.unitCost)}
                    {l.actualBaseQuantity !== null && `, thực tế ${quantity(l.actualBaseQuantity)} đơn vị gốc`}
                  </p>
                </div>
                <p className="tabular-nums">{money(l.amount)}</p>
              </li>
            ))}
          </ul>
          <dl>
            {p.freightCost > 0 && <DetailRow label="Tiền hàng">{money(p.goodsTotal)}</DetailRow>}
            {p.freightCost > 0 && <DetailRow label="Phí vận chuyển">{money(p.freightCost)}</DetailRow>}
            <DetailRow label="Tổng cộng" strong>
              {money(p.total)}
            </DetailRow>
            {p.paid > 0 && <DetailRow label={`Trả ngay, ${methodName(p.paymentMethod ?? "Cash").toLowerCase()}`}>{money(p.paid)}</DetailRow>}
            {p.payable > 0 && <DetailRow label="Ghi nợ">{money(p.payable)}</DetailRow>}
          </dl>
          <ErrorNote error={pdf.error} />
          <Button kind="secondary" disabled={pdf.isPending} onClick={() => pdf.mutate()}>
            <Download aria-hidden className="size-4" />
            Tải PDF để in
          </Button>
        </div>
      )}
    </Sheet>
  );
}
