"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Download } from "lucide-react";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { type Column, DataTable } from "@/components/data-table";
import { BackLink, Button, Checkbox, ErrorNote, inputClass, PageHeader, Panel, SearchBox, SuccessNote, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { dateTime, money, parseDecimal, quantity } from "@/lib/format";
import { STOCK_KEYS } from "@/lib/refresh";
import { useCan } from "@/lib/session";
import type { StockCount, StockCountLine } from "@/lib/types";
import { useUnsavedWarning } from "@/lib/unsaved";
import { CountStatus } from "../count-status";

export function CountPage() {
  const id = useSearchParams().get("id");
  const count = useQuery({ queryKey: ["stock-count", id], queryFn: () => api.get<StockCount>(`stock-counts/${id}`), enabled: id !== null, refetchOnWindowFocus: false });
  return (
    <>
      <BackLink href="/stock-counts/">Danh sách phiếu kiểm</BackLink>
      {id === null && <ErrorNote error="Địa chỉ này thiếu mã phiếu kiểm. Hãy mở phiếu từ danh sách." />}
      <ErrorNote error={count.error} />
      {count.data && <Count count={count.data} />}
    </>
  );
}

type Edit = { counted: string; note: string };

const toEdit = (line: StockCountLine): Edit => ({ counted: line.counted === null ? "" : String(line.counted).replace(".", ","), note: line.note ?? "" });
const signed = (value: number, text: string) => <span className={value < 0 ? "font-medium text-oxide" : value > 0 ? "font-medium text-good" : ""}>{(value > 0 ? "+" : "") + text}</span>;

function Count({ count }: { count: StockCount }) {
  const can = useCan();
  const queries = useQueryClient();
  const counting = count.status === "Counting";
  const [edits, setEdits] = useState<Record<string, Edit>>({});
  const [search, setSearch] = useState("");
  const [onlyMissing, setOnlyMissing] = useState(false);
  const [reveal, setReveal] = useState(false);
  const [note, setNote] = useState("");
  const [message, setMessage] = useState("");
  const showBook = !counting || reveal;
  const dirty = Object.keys(edits).length > 0;
  useUnsavedWarning(dirty);

  const accept = (updated: StockCount) => {
    queries.setQueryData(["stock-count", count.id], updated);
    void queries.invalidateQueries({ queryKey: ["stock-counts"] });
  };
  const invalid = Object.values(edits).some((e) => e.counted.trim() !== "" && (parseDecimal(e.counted) ?? -1) < 0);
  const save = useMutation({
    mutationFn: () => api.put<StockCount>(`stock-counts/${count.id}/counts`, { entries: Object.entries(edits).map(([lineId, e]) => ({ lineId, counted: parseDecimal(e.counted), note: e.note.trim() || null })) }),
    onSuccess: (updated) => {
      setEdits({});
      accept(updated);
      setMessage("Đã lưu số đếm.");
    },
  });
  const approve = useMutation({
    mutationFn: () => api.post<StockCount>(`stock-counts/${count.id}/approve`, { note: note.trim() || null }),
    onSuccess: (updated) => {
      accept(updated);
      for (const name of STOCK_KEYS) void queries.invalidateQueries({ queryKey: [name] });
      setMessage("Đã duyệt. Tồn kho đã điều chỉnh theo số đếm.");
    },
  });
  const cancel = useMutation({
    mutationFn: () => api.post<StockCount>(`stock-counts/${count.id}/cancel`),
    onSuccess: (updated) => {
      setEdits({});
      accept(updated);
      setMessage("Đã hủy phiếu. Tồn kho giữ nguyên.");
    },
  });
  const pdf = useMutation({ mutationFn: () => api.download(`stock-counts/${count.id}/pdf`, { blank: counting }) });

  const edit = (line: StockCountLine, change: Partial<Edit>) => {
    setMessage("");
    setEdits((all) => {
      const next = { ...toEdit(line), ...all[line.id], ...change };
      const saved = toEdit(line);
      if (next.counted !== saved.counted || next.note !== saved.note) return { ...all, [line.id]: next };
      return Object.fromEntries(Object.entries(all).filter(([id]) => id !== line.id));
    });
  };
  const words = search.trim().toLowerCase();
  const rows = count.lines.filter((l) => (!onlyMissing || l.counted === null) && (words === "" || `${l.code} ${l.name}`.toLowerCase().includes(words)));

  const columns: Column<StockCountLine>[] = [
    {
      header: "Mặt hàng",
      wrap: true,
      cell: (l) => (
        <>
          <span className="block min-w-32 font-medium">{l.name}</span>
          <span className="block text-muted">{l.code}</span>
        </>
      ),
    },
    ...(showBook ? [{ header: "Trên sổ", right: true, cell: (l: StockCountLine) => quantity(l.snapshot) }] : []),
    {
      header: "Đếm được",
      right: true,
      cell: (l) => {
        if (!counting) return l.counted === null ? "Không đếm" : quantity(l.counted);
        const value = edits[l.id]?.counted ?? toEdit(l).counted;
        const bad = value.trim() !== "" && (parseDecimal(value) ?? -1) < 0;
        return (
          <span className="inline-flex items-center gap-2">
            <input aria-label={`Số đếm được của ${l.name}`} aria-invalid={bad} inputMode="decimal" className={`${inputClass} w-20! text-right sm:w-24! ${bad ? "border-oxide" : ""}`} value={value} onChange={(e) => edit(l, { counted: e.target.value })} />
            <span className="w-8 text-left text-muted">{l.baseUnit}</span>
          </span>
        );
      },
    },
    ...(showBook
      ? [
          { header: "Lệch", right: true, cell: (l: StockCountLine) => l.variance !== null && signed(l.variance, quantity(l.variance)) },
          ...(count.includesCost ? [{ header: "Giá trị lệch", right: true, hideBelow: "md" as const, cell: (l: StockCountLine) => l.variance !== null && signed(l.varianceValue, money(l.varianceValue)) }] : []),
        ]
      : []),
    {
      header: "Ghi chú",
      wrap: true,
      hideBelow: "md",
      cell: (l) => (counting ? <input aria-label={`Ghi chú cho ${l.name}`} maxLength={200} className={inputClass} value={edits[l.id]?.note ?? toEdit(l).note} onChange={(e) => edit(l, { note: e.target.value })} /> : l.note),
    },
  ];

  return (
    <>
      <PageHeader title={`Phiếu kiểm ${count.number}`} description={`${count.scope}. ${count.createdByName} bắt đầu lúc ${dateTime(count.startedAt)}.`}>
        <Button kind="secondary" disabled={pdf.isPending} onClick={() => pdf.mutate()}>
          <Download aria-hidden className="size-4" />
          {counting ? "Tải phiếu đếm để in" : "Tải PDF"}
        </Button>
      </PageHeader>
      <div className="space-y-4">
        <ErrorNote error={pdf.error} />
        <SuccessNote>{message}</SuccessNote>
        <Panel>
          <div className="mb-3 flex flex-wrap items-center gap-x-4 gap-y-2 text-sm">
            <CountStatus status={count.status} />
            <span>
              Đã đếm {count.counted}/{count.lines.length} mặt hàng
            </span>
            {count.approvedAt && (
              <span className="text-muted">
                {count.approvedByName} duyệt lúc {dateTime(count.approvedAt)}
              </span>
            )}
            {showBook && count.includesCost && count.counted > 0 && (
              <span>
                Thừa {money(count.surplus)}, thiếu {money(Math.abs(count.shortage))}
              </span>
            )}
          </div>
          {count.note && <p className="mb-3 text-sm">Ghi chú: {count.note}</p>}
          <div className="mb-3 flex flex-wrap items-center gap-x-4 gap-y-2">
            <SearchBox label="Tìm trong phiếu" value={search} onChange={setSearch} />
            {counting && <Checkbox label="Chỉ hàng chưa đếm" checked={onlyMissing} onChange={setOnlyMissing} />}
            {counting && can("ApproveStockCount") && <Checkbox label="Hiện số trên sổ" checked={reveal} onChange={setReveal} />}
          </div>
          {counting && !reveal && <p className="mb-3 text-sm text-muted">Số trên sổ được giấu để đếm khách quan. Người có quyền duyệt mới bật xem được.</p>}
          <form
            onSubmit={(e) => {
              e.preventDefault();
              save.mutate();
            }}
          >
            <DataTable<StockCountLine> label="Các mặt hàng cần đếm" rows={rows} rowKey={(l) => l.id} empty="Không có mặt hàng nào khớp." columns={columns} showAll />
            {counting && (
              <div className="sticky bottom-0 -mx-4 mt-3 space-y-2 glass-edge rounded-b-2xl border-t border-line px-4 py-3 sm:-mx-5 sm:px-5">
                {invalid && <ErrorNote error="Số đếm phải là số không âm. Hàng lẻ gõ dấu phẩy, ví dụ 12,5." />}
                <ErrorNote error={save.error} />
                <Button type="submit" disabled={!dirty || invalid || save.isPending}>
                  {save.isPending ? "Đang lưu…" : dirty ? `Lưu ${Object.keys(edits).length} dòng vừa nhập` : "Chưa có gì mới để lưu"}
                </Button>
              </div>
            )}
          </form>
        </Panel>
        {counting && (
          <Panel title="Kết thúc phiếu">
            <div className="max-w-xl space-y-4">
              {can("ApproveStockCount") ? (
                <>
                  <p className="text-sm text-muted">Duyệt thì tồn kho được cộng hoặc trừ đúng phần chênh lệch. Mặt hàng chưa đếm giữ nguyên số trên sổ.</p>
                  <TextField label="Ghi chú khi duyệt" hint="Không bắt buộc" maxLength={300} value={note} onChange={setNote} />
                </>
              ) : (
                <p className="text-sm text-muted">Đếm xong thì báo người có quyền duyệt. Tồn kho chỉ thay đổi sau khi duyệt.</p>
              )}
              <ErrorNote error={approve.error ?? cancel.error} />
              <div className="flex flex-wrap gap-2">
                {can("ApproveStockCount") && (
                  <Button disabled={dirty || count.counted === 0 || approve.isPending} onClick={() => approve.mutate()}>
                    {approve.isPending ? "Đang duyệt…" : "Duyệt và điều chỉnh kho"}
                  </Button>
                )}
                <Button kind="secondary" className="text-oxide" disabled={cancel.isPending} onClick={() => window.confirm("Hủy phiếu kiểm này? Số đã đếm không được dùng để điều chỉnh kho.") && cancel.mutate()}>
                  Hủy phiếu kiểm
                </Button>
              </div>
              {dirty && <p className="text-sm text-muted">Lưu số vừa nhập trước rồi mới duyệt được.</p>}
            </div>
          </Panel>
        )}
      </div>
    </>
  );
}
