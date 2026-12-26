"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Download } from "lucide-react";
import { useState } from "react";
import { Badge, Button, ErrorNote, Sheet, TextField } from "@/components/ui";
import { api, newIdempotencyKey } from "@/lib/api";
import { dateTime, methodName, money, quantity } from "@/lib/format";
import { useCan } from "@/lib/session";
import type { InvoiceDetail, OpenShift } from "@/lib/types";

function Row({ label, children, strong }: { label: string; children: React.ReactNode; strong?: boolean }) {
  return (
    <div className={`flex justify-between gap-4 py-1 ${strong ? "text-base font-semibold" : ""}`}>
      <dt className={strong ? "" : "text-muted"}>{label}</dt>
      <dd className="text-right tabular-nums">{children}</dd>
    </div>
  );
}

export function InvoiceSheet({ id, onClose }: { id: string; onClose: () => void }) {
  const can = useCan();
  const queries = useQueryClient();
  const [cancelling, setCancelling] = useState(false);
  const [dirty, setDirty] = useState(false);
  const invoice = useQuery({ queryKey: ["invoice", id], queryFn: () => api.get<InvoiceDetail>(`invoices/${id}`) });
  const i = invoice.data;

  const download = useMutation({
    mutationFn: () => api.file(`invoices/${id}/pdf`, { paper: "A5" }),
    onSuccess: (file) => {
      const link = document.createElement("a");
      link.href = URL.createObjectURL(file);
      link.download = `hoa-don-${i?.number}.pdf`;
      link.click();
      URL.revokeObjectURL(link.href);
      void queries.invalidateQueries({ queryKey: ["invoice", id] });
    },
  });

  return (
    <Sheet title={i ? `Hóa đơn ${i.number}` : "Hóa đơn"} onClose={onClose} dirty={dirty}>
      <ErrorNote error={invoice.error} />
      {i && (
        <div className="space-y-5 text-sm">
          {i.status === "Cancelled" && (
            <div className="rounded bg-oxide-wash px-3 py-2 text-oxide">
              <p className="font-medium">
                {i.cancelledBy} đã hủy lúc {i.cancelledAt && dateTime(i.cancelledAt)}
              </p>
              <p>Lý do: {i.cancelReason}</p>
              {i.refundedFrom && <p>Tiền hoàn: {i.refundedFrom === "Drawer" ? "lấy từ két của ca" : "lấy từ nguồn khác, không qua két"}</p>}
            </div>
          )}
          <dl>
            <Row label="Bán lúc">{dateTime(i.completedAt)}</Row>
            <Row label="Thu ngân">{i.cashierName}</Row>
            <Row label="Khách hàng">
              {i.customerName}
              {i.customerPhone && `, ${i.customerPhone}`}
            </Row>
            {i.projectName && <Row label="Công trình">{i.projectName}</Row>}
            {i.receiverName && <Row label="Người nhận">{i.receiverName}</Row>}
            <Row label="Đã in">{i.printCount === 0 ? "Chưa in" : `${i.printCount} lần`}</Row>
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
            {(i.lineDiscounts > 0 || i.orderDiscount > 0 || i.roundingDiscount !== 0) && <Row label="Tiền hàng">{money(i.subtotal)}</Row>}
            {i.lineDiscounts + i.orderDiscount > 0 && <Row label="Giảm giá">{money(-(i.lineDiscounts + i.orderDiscount))}</Row>}
            {i.roundingDiscount !== 0 && <Row label="Làm tròn">{money(-i.roundingDiscount)}</Row>}
            <Row label="Tổng cộng" strong>
              {money(i.total)}
            </Row>
            {i.payments.map((p, index) => (
              <Row key={index} label={methodName(p.method)}>
                {money(p.amount)}
              </Row>
            ))}
            {i.debt > 0 && (
              <Row label="Ghi nợ">
                <Badge kind="warning">{money(i.debt)}</Badge>
              </Row>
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

const OTHER = "other";

function CancelForm({ invoice, onDirty, onDone }: { invoice: InvoiceDetail; onDirty: (dirty: boolean) => void; onDone: () => void }) {
  const queries = useQueryClient();
  const [key] = useState(newIdempotencyKey);
  const [reason, setReason] = useState("");
  const [source, setSource] = useState("");
  const refunds = invoice.paid > 0;
  const shifts = useQuery({ queryKey: ["shifts", "open"], queryFn: () => api.get<OpenShift[]>("shifts/open"), enabled: refunds, staleTime: 0 });

  const cancel = useMutation({
    mutationFn: () =>
      api.post<InvoiceDetail>(
        `invoices/${invoice.id}/cancel`,
        { reason, refundFrom: !refunds ? null : source === OTHER ? "Other" : "Drawer", refundShiftId: refunds && source !== OTHER ? source : null },
        key,
      ),
    onSuccess: (updated) => {
      queries.setQueryData(["invoice", invoice.id], updated);
      void queries.invalidateQueries({ queryKey: ["invoices"] });
      void queries.invalidateQueries({ queryKey: ["reports"] });
      onDone();
    },
  });

  return (
    <form
      className="space-y-4 rounded border border-oxide/40 p-4"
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
      {refunds && (
        <fieldset>
          <legend className="mb-1 font-medium">Hoàn {money(invoice.paid)} cho khách từ đâu?</legend>
          <ErrorNote error={shifts.error} />
          {shifts.data?.map((s) => (
            <label key={s.shiftId} className="flex min-h-10 items-center gap-2">
              <input type="radio" name="source" className="size-4 accent-steel" value={s.shiftId} required checked={source === s.shiftId} onChange={() => setSource(s.shiftId)} />
              Két ca của {s.cashierName}, mở {dateTime(s.openedAt)}
            </label>
          ))}
          <label className="flex min-h-10 items-center gap-2">
            <input type="radio" name="source" className="size-4 accent-steel" value={OTHER} required checked={source === OTHER} onChange={() => setSource(OTHER)} />
            Nguồn khác, không lấy từ két
          </label>
          <p className="text-muted">Chỉ tiền lấy từ két mới trừ vào kết toán của thu ngân.</p>
        </fieldset>
      )}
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
