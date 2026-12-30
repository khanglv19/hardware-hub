"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Download } from "lucide-react";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { DataTable, RowButton } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { type MoneyChoice, MoneyChoiceField, moneyMethod, moneyShift, moneySource } from "@/components/money-choice";
import { Badge, Button, Checkbox, ErrorNote, MoneyField, PageHeader, Panel, SearchBox, Sheet, SuccessNote, TextField } from "@/components/ui";
import { api, newIdempotencyKey } from "@/lib/api";
import { addDays, date, money, moneyOrDash, todayIso } from "@/lib/format";
import { useDebounced } from "@/lib/hooks";
import { useCan } from "@/lib/session";
import type { Debtor, DebtStatement, OpenDebtItem } from "@/lib/types";

type Party = "customer" | "supplier";

const text = {
  customer: {
    title: "Khách nợ",
    description: "Tiền khách trả được thu ở quầy và ghi vào ca. Ở đây xem nợ, in đối chiếu và xóa nợ lẻ.",
    empty: "Không có khách nào đang nợ.",
    party: "Khách hàng",
    owes: "Đang nợ",
  },
  supplier: {
    title: "Nợ nhà cung cấp",
    description: "Tiền cửa hàng còn phải trả. Khoản trả được trừ vào phiếu nhập cũ nhất trước.",
    empty: "Cửa hàng không nợ nhà cung cấp nào.",
    party: "Nhà cung cấp",
    owes: "Còn phải trả",
  },
};

export function Debts({ party }: { party: Party }) {
  const t = text[party];
  const [search, setSearch] = useState("");
  const [everyone, setEveryone] = useState(false);
  const [openId, setOpenId] = useState(useSearchParams().get("id"));
  const filter = { search: useDebounced(search), onlyWithDebt: !everyone };
  const debtors = useQuery({ queryKey: [`${party}-debts`, "list", filter], queryFn: () => api.get<Debtor[]>(`${party}-debts`, filter), placeholderData: keepPreviousData });
  const sum = (pick: (d: Debtor) => number) => money(debtors.data?.reduce((n, d) => n + pick(d), 0) ?? 0);

  return (
    <>
      <PageHeader title={t.title} description={t.description} />
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <SearchBox label="Tìm theo tên, mã hoặc số điện thoại" value={search} onChange={setSearch} />
        <Checkbox boxed label="Kể cả nơi đã hết nợ" checked={everyone} onChange={setEveryone} />
      </div>
      <Panel title={debtors.data && `Tổng ${sum((d) => d.outstanding)}, quá hạn ${sum((d) => d.overdue)}`}>
        <DataTable<Debtor>
          label={t.title}
          rows={debtors.data}
          error={debtors.error}
          busy={debtors.isPlaceholderData}
          rowKey={(d) => d.partyId}
          empty={search.trim() ? "Không tìm thấy ai khớp." : t.empty}
          columns={[
            {
              header: t.party,
              wrap: true,
              cell: (d) => (
                <>
                  <RowButton onClick={() => setOpenId(d.partyId)}>{d.name}</RowButton>
                  <span className="block text-muted">{d.phone ?? d.code}</span>
                </>
              ),
            },
            { header: t.owes, right: true, cell: (d) => <span className="font-medium">{money(d.outstanding)}</span> },
            { header: "Quá hạn", right: true, hideBelow: "sm", cell: (d) => <span className={d.overdue > 0 ? "text-oxide" : ""}>{moneyOrDash(d.overdue)}</span> },
            { header: "Nợ cũ nhất từ", hideBelow: "md", cell: (d) => d.oldestOpenAt && date(d.oldestOpenAt) },
            ...(party === "customer" ? [{ header: "Hạn mức", right: true, hideBelow: "md" as const, cell: (d: Debtor) => money(d.creditLimit) }] : []),
          ]}
        />
      </Panel>
      {openId && <DebtSheet party={party} id={openId} onClose={() => setOpenId(null)} />}
    </>
  );
}

function DebtSheet({ party, id, onClose }: { party: Party; id: string; onClose: () => void }) {
  const t = text[party];
  const can = useCan();
  const [range, setRange] = useState(() => ({ from: addDays(todayIso(), -90), to: todayIso() }));
  const [acting, setActing] = useState(false);
  const [dirty, setDirty] = useState(false);
  const [done, setDone] = useState<{ message: string; paymentId?: string } | null>(null);
  const path = `${party}-debts/${id}`;
  // Tìm trong danh sách đầy đủ vì trả hết thì không còn trong danh sách đang nợ
  const debtor = useQuery({ queryKey: [`${party}-debts`, "all"], queryFn: () => api.get<Debtor[]>(`${party}-debts`, { onlyWithDebt: false }), select: (all) => all.find((d) => d.partyId === id) }).data;
  const items = useQuery({ queryKey: [`${party}-debts`, id, "items"], queryFn: () => api.get<OpenDebtItem[]>(`${path}/items`) });
  const statement = useQuery({ queryKey: [`${party}-debts`, id, "statement", range], queryFn: () => api.get<DebtStatement>(`${path}/statement`, range), placeholderData: keepPreviousData });
  const pdf = useMutation({ mutationFn: (file: { path: string; range?: typeof range }) => api.download(file.path, file.range) });
  const owed = debtor?.outstanding ?? 0;
  const canAct = owed > 0 && can(party === "customer" ? "WriteOffDebt" : "ReceiveGoods");
  const finish = (result: typeof done) => {
    setDone(result);
    setActing(false);
    setDirty(false);
  };
  const form = { id, owed, onDirty: setDirty, onDone: finish, onCancel: () => { setActing(false); setDirty(false); } };

  return (
    <Sheet title={debtor?.name ?? t.party} dirty={dirty} onClose={onClose}>
      <div className="space-y-6 text-sm">
        <div className="space-y-3">
          <p className="text-base">
            {t.owes} <span className="font-semibold tabular-nums">{money(owed)}</span>
            {debtor && debtor.overdue > 0 && <span className="text-oxide">, quá hạn {money(debtor.overdue)}</span>}
          </p>
          <SuccessNote>{done?.message}</SuccessNote>
          {done?.paymentId && (
            <Button kind="secondary" disabled={pdf.isPending} onClick={() => pdf.mutate({ path: `supplier-payments/${done.paymentId}/pdf` })}>
              <Download aria-hidden className="size-4" />
              Tải phiếu chi để in
            </Button>
          )}
          {canAct &&
            (acting ? (
              party === "customer" ? <WriteOffForm {...form} /> : <PayForm {...form} />
            ) : (
              <Button
                kind={party === "customer" ? "secondary" : "primary"}
                onClick={() => {
                  setDone(null);
                  setActing(true);
                }}
              >
                {party === "customer" ? "Xóa nợ" : "Trả nợ"}
              </Button>
            ))}
        </div>

        <section>
          <h3 className="mb-2 font-semibold">Khoản còn nợ</h3>
          <ErrorNote error={items.error} />
          {items.data?.length === 0 && <p className="text-muted">Không còn khoản nào.</p>}
          {items.data && items.data.length > 0 && (
            <ul className="divide-y divide-line border-y border-line">
              {items.data.map((i) => (
                <li key={i.id} className="flex justify-between gap-4 py-2">
                  <div>
                    <p>
                      {i.documentNumber} {i.isOverdue && <Badge kind="danger">Quá hạn</Badge>}
                    </p>
                    <p className="text-muted">
                      {date(i.incurredAt)}
                      {i.dueDate && `, hạn ${date(i.dueDate)}`}
                      {i.projectName && `, ${i.projectName}`}
                    </p>
                  </div>
                  <p className="text-right tabular-nums">
                    {money(i.outstanding)}
                    {i.outstanding < i.original && <span className="block text-muted">trên {money(i.original)}</span>}
                  </p>
                </li>
              ))}
            </ul>
          )}
        </section>

        <section>
          <h3 className="mb-2 font-semibold">Sao kê</h3>
          <div className="mb-3 flex flex-wrap items-center gap-2">
            <DateRange value={range} onChange={setRange} />
            <Button kind="secondary" disabled={pdf.isPending} onClick={() => pdf.mutate({ path: `${path}/statement/pdf`, range })}>
              <Download aria-hidden className="size-4" />
              Tải bảng đối chiếu
            </Button>
          </div>
          <ErrorNote error={pdf.error ?? statement.error} />
          {statement.data && (
            <div className={`overflow-x-auto ${statement.isPlaceholderData ? "opacity-60" : ""}`} role="region" aria-label="Sao kê" tabIndex={0}>
              <table className="w-full">
                <thead>
                  <tr className="border-b border-line text-muted">
                    <th scope="col" className="py-2 pr-3 text-left font-medium">Ngày</th>
                    <th scope="col" className="py-2 pr-3 text-left font-medium">Nội dung</th>
                    <th scope="col" className="py-2 pr-3 text-right font-medium">Tăng, giảm</th>
                    <th scope="col" className="py-2 text-right font-medium">Còn nợ</th>
                  </tr>
                </thead>
                <tbody className="[&_td]:py-2 [&_td]:pr-3 [&_td:last-child]:pr-0">
                  <tr className="border-b border-line/60">
                    <td colSpan={3} className="text-muted">Nợ đầu kỳ</td>
                    <td className="text-right">{money(statement.data.openingBalance)}</td>
                  </tr>
                  {statement.data.lines.map((l, index) => (
                    <tr key={index} className="border-b border-line/60">
                      <td>{date(l.at)}</td>
                      <td>
                        {l.description} <span className="text-muted">{l.documentNumber}</span>
                      </td>
                      <td className="text-right whitespace-nowrap">{l.increase > 0 ? `+${money(l.increase)}` : money(-l.decrease)}</td>
                      <td className="text-right">{money(l.balance)}</td>
                    </tr>
                  ))}
                  <tr className="font-semibold">
                    <td colSpan={3}>Nợ cuối kỳ</td>
                    <td className="text-right">{money(statement.data.closingBalance)}</td>
                  </tr>
                </tbody>
              </table>
            </div>
          )}
        </section>
      </div>
    </Sheet>
  );
}

interface FormProps {
  id: string;
  owed: number;
  onDirty: (dirty: boolean) => void;
  onDone: (result: { message: string; paymentId?: string }) => void;
  onCancel: () => void;
}

function useRefresh(party: Party) {
  const queries = useQueryClient();
  return () => {
    for (const key of [`${party}-debts`, `${party}s`, "reports"]) void queries.invalidateQueries({ queryKey: [key] });
  };
}

function PayForm({ id, owed, onDirty, onDone, onCancel }: FormProps) {
  const refresh = useRefresh("supplier");
  const [key] = useState(newIdempotencyKey);
  const [amount, setAmount] = useState<number | null>(null);
  const [source, setSource] = useState<MoneyChoice>("");
  const [note, setNote] = useState("");
  const pay = useMutation({
    mutationFn: () =>
      api.post<{ paymentId: string; number: string }>(`supplier-debts/${id}/payments`, { amount: amount ?? 0, method: moneyMethod(source), note: note.trim() || null, paidFrom: moneySource(source), shiftId: moneyShift(source) }, key),
    onSuccess: ({ paymentId, number }) => {
      refresh();
      onDone({ message: `Đã trả ${money(amount ?? 0)}, phiếu chi ${number}.`, paymentId });
    },
  });
  return (
    <form
      className="space-y-4 rounded-xl border border-line p-4"
      onSubmit={(e) => {
        e.preventDefault();
        pay.mutate();
      }}
    >
      <div>
        <MoneyField label="Số tiền trả" required value={amount} onChange={(v) => { setAmount(v); onDirty(true); }} />
        <Button kind="quiet" onClick={() => { setAmount(owed); onDirty(true); }}>
          Trả hết {money(owed)}
        </Button>
      </div>
      <MoneyChoiceField legend="Trả bằng gì?" transfer value={source} onChange={setSource} />
      <TextField label="Ghi chú" hint="Không bắt buộc" maxLength={300} value={note} onChange={setNote} />
      <ErrorNote error={pay.error} />
      <div className="flex flex-wrap gap-2">
        <Button type="submit" disabled={pay.isPending || !amount}>
          {pay.isPending ? "Đang lưu…" : "Lưu phiếu chi"}
        </Button>
        <Button kind="secondary" onClick={onCancel}>
          Không trả nữa
        </Button>
      </div>
    </form>
  );
}

function WriteOffForm({ id, owed, onDirty, onDone, onCancel }: FormProps) {
  const refresh = useRefresh("customer");
  const [key] = useState(newIdempotencyKey);
  const [amount, setAmount] = useState<number | null>(null);
  const [reason, setReason] = useState("");
  const writeOff = useMutation({
    mutationFn: () => api.post<{ number: string }>(`customer-debts/${id}/write-offs`, { amount: amount ?? 0, reason }, key),
    onSuccess: ({ number }) => {
      refresh();
      onDone({ message: `Đã xóa ${money(amount ?? 0)} tiền nợ, phiếu ${number}.` });
    },
  });
  return (
    <form
      className="space-y-4 rounded-xl border border-oxide/40 p-4"
      onSubmit={(e) => {
        e.preventDefault();
        writeOff.mutate();
      }}
    >
      <p className="text-muted">Xóa nợ là cửa hàng bỏ khoản tiền này, không thu nữa. Khoản xóa vẫn hiện trong sao kê.</p>
      <MoneyField label={`Số tiền xóa, nhiều nhất ${money(owed)}`} required value={amount} onChange={(v) => { setAmount(v); onDirty(true); }} />
      <TextField label="Lý do" required maxLength={300} value={reason} onChange={(v) => { setReason(v); onDirty(true); }} />
      <ErrorNote error={writeOff.error} />
      <div className="flex flex-wrap gap-2">
        <Button type="submit" kind="danger" disabled={writeOff.isPending || !amount}>
          {writeOff.isPending ? "Đang xóa…" : "Xóa nợ"}
        </Button>
        <Button kind="secondary" onClick={onCancel}>
          Không xóa
        </Button>
      </div>
    </form>
  );
}
