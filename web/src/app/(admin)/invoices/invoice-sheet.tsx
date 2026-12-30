"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Download } from "lucide-react";
import { useState } from "react";
import { type MoneyChoice, MoneyChoiceField, moneyShift, moneySource } from "@/components/money-choice";
import { Badge, Button, DetailRow, ErrorNote, Sheet, TextField } from "@/components/ui";
import { api, newIdempotencyKey } from "@/lib/api";
import { dateTime, methodName, money, quantity } from "@/lib/format";
import { useCan } from "@/lib/session";
import type { InvoiceDetail } from "@/lib/types";

export function InvoiceSheet({ id, onClose }: { id: string; onClose: () => void }) {
  const can = useCan();
  const queries = useQueryClient();
  const [cancelling, setCancelling] = useState(false);
  const [dirty, setDirty] = useState(false);
  const invoice = useQuery({ queryKey: ["invoice", id], queryFn: () => api.get<InvoiceDetail>(`invoices/${id}`) });
  const i = invoice.data;

  const download = useMutation({
    mutationFn: () => api.download(`invoices/${id}/pdf`, { paper: "A5" }, "POST"),
    onSuccess: () => queries.invalidateQueries({ queryKey: ["invoice", id] }),
  });

  return (
    <Sheet title={i ? `Hóa đơn ${i.number}` : "Hóa đơn"} onClose={onClose} dirty={dirty}>
      <ErrorNote error={invoice.error} />
      {i && (
        <div className="space-y-5 text-sm">
          {i.status === "Cancelled" && (
            <div className="rounded-xl bg-oxide-wash px-3 py-2 text-oxide">
              <p className="font-medium">
                {i.cancelledBy} đã hủy lúc {i.cancelledAt && dateTime(i.cancelledAt)}
              </p>
              <p>Lý do: {i.cancelReason}</p>
              {i.refundedFrom && <p>Tiền hoàn: {i.refundedFrom === "Drawer" ? "lấy từ két của ca" : "lấy từ nguồn khác, không qua két"}</p>}
            </div>
          )}
          <dl>
            <DetailRow label="Bán lúc">{dateTime(i.completedAt)}</DetailRow>
            <DetailRow label="Thu ngân">{i.cashierName}</DetailRow>
            <DetailRow label="Khách hàng">
              {i.customerName}
              {i.customerPhone && `, ${i.customerPhone}`}
            </DetailRow>
            {i.projectName && <DetailRow label="Công trình">{i.projectName}</DetailRow>}
            {i.receiverName && <DetailRow label="Người nhận">{i.receiverName}</DetailRow>}
            <DetailRow label="Đã in">{i.printCount === 0 ? "Chưa in" : `${i.printCount} lần`}</DetailRow>
          </dl>

          <ul className="divide-y divide-line border-y border-line">
            {i.lines.map((l, index) => (
              <li key={index} className="flex justify-between gap-4 py-2">
                <div>
                  <p>{l.productName}</p>
                  <p className="text-muted tabular-nums">
                    {quantity(l.quantity)} {l.unitName} × {money(l.unitPrice)}
                    {l.discount > 0 && `, giảm ${money(l.discount)}`}
                  </p>
                </div>
                <p className="tabular-nums">{money(l.amount)}</p>
              </li>
            ))}
          </ul>

          <dl>
            {(i.lineDiscounts > 0 || i.orderDiscount > 0 || i.roundingDiscount !== 0) && <DetailRow label="Tiền hàng">{money(i.subtotal)}</DetailRow>}
            {i.lineDiscounts + i.orderDiscount > 0 && <DetailRow label="Giảm giá">{money(-(i.lineDiscounts + i.orderDiscount))}</DetailRow>}
            {i.roundingDiscount !== 0 && <DetailRow label="Làm tròn">{money(-i.roundingDiscount)}</DetailRow>}
            <DetailRow label="Tổng cộng" strong>
              {money(i.total)}
            </DetailRow>
            {i.payments.map((p, index) => (
              <DetailRow key={index} label={methodName(p.method)}>
                {money(p.amount)}
              </DetailRow>
            ))}
            {i.debt > 0 && (
              <DetailRow label="Ghi nợ">
                <Badge kind="warning">{money(i.debt)}</Badge>
              </DetailRow>
            )}
          </dl>

          <ErrorNote error={download.error} />
          {cancelling ? (
            <CancelForm invoice={i} onDirty={setDirty} onDone={() => { setCancelling(false); setDirty(false); }} />
          ) : (
            <div className="flex flex-wrap gap-2">
              <Button kind="secondary" disabled={download.isPending} onClick={() => download.mutate()}>
                <Download aria-hidden className="size-4" />
                {i.printCount > 0 ? "Tải PDF để in lại" : "Tải PDF để in"}
              </Button>
              {i.status === "Completed" && can("CancelCompletedInvoice") && (
                <Button kind="secondary" className="text-oxide" onClick={() => setCancelling(true)}>
                  Hủy hóa đơn
                </Button>
              )}
            </div>
          )}
          {!cancelling && i.printCount > 0 && <p className="text-muted">Bản tải thêm có chữ “Bản in lại” và được ghi vào nhật ký.</p>}
        </div>
      )}
    </Sheet>
  );
}

function CancelForm({ invoice, onDirty, onDone }: { invoice: InvoiceDetail; onDirty: (dirty: boolean) => void; onDone: () => void }) {
  const queries = useQueryClient();
  const [key] = useState(newIdempotencyKey);
  const [reason, setReason] = useState("");
  const [source, setSource] = useState<MoneyChoice>("");
  const refunds = invoice.paid > 0;

  const cancel = useMutation({
    mutationFn: () =>
      api.post<InvoiceDetail>(`invoices/${invoice.id}/cancel`, { reason, refundFrom: refunds ? moneySource(source) : null, refundShiftId: refunds ? moneyShift(source) : null }, key),
    onSuccess: (updated) => {
      queries.setQueryData(["invoice", invoice.id], updated);
      void queries.invalidateQueries({ queryKey: ["invoices"] });
      void queries.invalidateQueries({ queryKey: ["reports"] });
      onDone();
    },
  });

  return (
    <form
      className="space-y-4 rounded-xl border border-oxide/40 p-4"
      onSubmit={(e) => {
        e.preventDefault();
        cancel.mutate();
      }}
    >
      <div>
        <h3 className="font-semibold">Hủy hóa đơn {invoice.number}</h3>
        <p className="mt-1 text-muted">Hàng được nhập lại kho{invoice.debt > 0 && ", khoản nợ được xóa"}. Hóa đơn vẫn còn trong danh sách với chữ “Đã hủy”.</p>
      </div>
      <TextField label="Lý do hủy" value={reason} required maxLength={500} onChange={(v) => { setReason(v); onDirty(v !== ""); }} />
      {refunds && <MoneyChoiceField legend={`Hoàn ${money(invoice.paid)} cho khách từ đâu?`} value={source} onChange={setSource} />}
      <ErrorNote error={cancel.error} />
      <div className="flex flex-wrap gap-2">
        <Button type="submit" kind="danger" disabled={cancel.isPending}>
          {cancel.isPending ? "Đang hủy…" : "Hủy hóa đơn"}
        </Button>
        <Button kind="secondary" onClick={onDone}>
          Không hủy
        </Button>
      </div>
    </form>
  );
}
