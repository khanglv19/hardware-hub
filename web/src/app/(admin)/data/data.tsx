"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Download } from "lucide-react";
import { useState } from "react";
import { DataTable } from "@/components/data-table";
import { DateRange } from "@/components/date-range";
import { Badge, Button, ErrorNote, Field, inputClass, PageHeader, Panel, SelectField, SuccessNote } from "@/components/ui";
import { api } from "@/lib/api";
import { monthStart, todayIso } from "@/lib/format";
import type { ExportKind, ImportKind, ImportPreview } from "@/lib/types";

export function DataExchange() {
  return (
    <>
      <PageHeader title="Nhập, xuất Excel" description="Đưa danh mục có sẵn vào phần mềm, hoặc lấy số liệu ra để làm việc trên Excel." />
      <div className="space-y-4">
        <ImportPanel />
        <ExportPanel />
        <SamplePanel />
      </div>
    </>
  );
}

const imports: { value: ImportKind; label: string }[] = [
  { value: "Products", label: "Danh mục hàng và bảng giá" },
  { value: "Customers", label: "Khách hàng và nợ đầu kỳ" },
  { value: "Suppliers", label: "Nhà cung cấp và nợ đầu kỳ" },
  { value: "OpeningStock", label: "Tồn kho đầu kỳ" },
];

const rowStates = { Ok: ["good", "Sẽ nhập"], Error: ["danger", "Lỗi"], Duplicate: ["neutral", "Đã có"] } as const;

function ImportPanel() {
  const queries = useQueryClient();
  const [kind, setKind] = useState<ImportKind>("Products");
  const [file, setFile] = useState<File | null>(null);
  const template = useMutation({ mutationFn: () => api.download(`imports/${kind}/template`) });
  const preview = useMutation({ mutationFn: (chosen: File) => api.upload<ImportPreview>(`imports/${kind}/preview`, chosen) });
  const run = useMutation({
    mutationFn: (chosen: File) => api.upload<{ imported: number }>(`imports/${kind}`, chosen),
    onSuccess: () => {
      setFile(null);
      preview.reset();
      // Nhập Excel có thể đụng tới hầu hết danh mục nên tải lại hết
      void queries.invalidateQueries();
    },
  });
  const p = preview.data;
  const count = (status: ImportPreview["rows"][number]["status"]) => p?.rows.filter((r) => r.status === status).length ?? 0;
  const reset = () => {
    preview.reset();
    run.reset();
    template.reset();
  };

  return (
    <Panel title="Nhập từ Excel">
      <div className="space-y-4">
        <div className="grid gap-4 sm:grid-cols-2">
          <SelectField
            label="Nhập gì"
            value={kind}
            onChange={(v) => {
              setKind(v as ImportKind);
              setFile(null);
              reset();
            }}
            options={imports}
          />
          <Field label="File Excel (.xlsx)" hint="Nhiều nhất 10 MB. Xem trước xong mới nhập.">
            {(id) => (
              <span className="relative block">
              <input
                // Đổi loại hoặc nhập xong thì ô chọn file trở về trống
                key={`${kind}${file === null}`}
                id={id}
                type="file"
                accept=".xlsx"
                className="peer sr-only"
                onChange={(e) => {
                  const chosen = e.target.files?.[0] ?? null;
                  if (chosen === null) return;
                  reset();
                  setFile(chosen);
                  preview.mutate(chosen);
                }}
              />
                {/* Nút chọn file có sẵn hiện chữ theo ngôn ngữ của trình duyệt nên vẽ lại bằng tiếng Việt */}
                <label htmlFor={id} className={`${inputClass} flex cursor-pointer items-center gap-3 peer-focus-visible:outline-3 peer-focus-visible:outline-tape`}>
                  <span className="rounded-lg bg-steel-wash px-2 font-medium text-steel">Chọn file</span>
                  <span className="truncate text-muted">{file?.name ?? "Chưa chọn"}</span>
                </label>
              </span>
            )}
          </Field>
        </div>
        <Button kind="secondary" disabled={template.isPending} onClick={() => template.mutate()}>
          <Download aria-hidden className="size-4" />
          Tải file mẫu
        </Button>
        <ErrorNote error={template.error ?? preview.error ?? run.error} />
        <SuccessNote>{run.data && `Đã nhập ${run.data.imported} dòng.`}</SuccessNote>
        {preview.isPending && <p className="text-sm text-muted">Đang đọc file…</p>}
        {file && p && (
          <>
            <div className="text-sm">
              <p>
                {file.name}: {p.valid} dòng sẽ nhập, {count("Duplicate")} dòng đã có nên bỏ qua, {count("Error")} dòng lỗi.
              </p>
              {p.unknownHeaders.length > 0 && <p className="text-muted">Không dùng tới các cột: {p.unknownHeaders.join(", ")}.</p>}
            </div>
            <Button disabled={p.valid === 0 || run.isPending} onClick={() => run.mutate(file)}>
              {run.isPending ? "Đang nhập…" : `Nhập ${p.valid} dòng`}
            </Button>
            <div className="max-h-[28rem] overflow-y-auto">
              <DataTable
                label="Xem trước file Excel"
                rows={p.rows}
                rowKey={(r) => String(r.rowNumber)}
                empty="File không có dòng dữ liệu nào."
                pinned={false}
                columns={[
                  { header: "Dòng", right: true, cell: (r) => r.rowNumber },
                  { header: "Kết quả", cell: (r) => <Badge kind={rowStates[r.status][0]}>{rowStates[r.status][1]}</Badge> },
                  { header: "Nội dung", wrap: true, cell: (r) => r.summary },
                  { header: "Vì sao", wrap: true, cell: (r) => r.message },
                ]}
              />
            </div>
          </>
        )}
      </div>
    </Panel>
  );
}

const exports: { value: ExportKind; label: string; dated?: boolean }[] = [
  { value: "PriceList", label: "Bảng giá bán" },
  { value: "Stock", label: "Tồn kho" },
  { value: "Receivables", label: "Khách nợ" },
  { value: "Payables", label: "Nợ nhà cung cấp" },
  { value: "Invoices", label: "Hóa đơn", dated: true },
  { value: "SalesReport", label: "Doanh thu và lãi", dated: true },
];

function ExportPanel() {
  const [range, setRange] = useState(() => ({ from: monthStart(todayIso()), to: todayIso() }));
  const download = useMutation({ mutationFn: (kind: ExportKind) => api.download(`exports/${kind}`, range) });
  const buttons = (dated: boolean) => (
    <div className="flex flex-wrap gap-2">
      {exports
        .filter((e) => (e.dated ?? false) === dated)
        .map((e) => (
          <Button key={e.value} kind="secondary" disabled={download.isPending} onClick={() => download.mutate(e.value)}>
            <Download aria-hidden className="size-4" />
            {e.label}
          </Button>
        ))}
    </div>
  );
  return (
    <Panel title="Xuất ra Excel">
      <div className="space-y-5">
        <div>
          <p className="mb-2 text-sm text-muted">Số liệu lúc này</p>
          {buttons(false)}
        </div>
        <div>
          <p className="mb-2 text-sm text-muted">Theo khoảng ngày</p>
          <div className="mb-3">
            <DateRange value={range} onChange={setRange} />
          </div>
          {buttons(true)}
        </div>
        <ErrorNote error={download.error} />
      </div>
    </Panel>
  );
}

function SamplePanel() {
  const queries = useQueryClient();
  const add = useMutation({ mutationFn: () => api.post<{ products: number; suppliers: number }>("sample-data"), onSuccess: () => queries.invalidateQueries() });
  return (
    <Panel title="Dữ liệu mẫu">
      <div className="max-w-prose space-y-3 text-sm">
        <p className="text-muted">Thêm sẵn ít mặt hàng, giá bán, nhà cung cấp và tồn kho để dùng thử. Mã đã có thì giữ nguyên. Chứng từ không xóa được, nên đừng thêm vào dữ liệu thật.</p>
        <ErrorNote error={add.error} />
        <SuccessNote>{add.data && (add.data.products + add.data.suppliers === 0 ? "Dữ liệu mẫu đã có sẵn, không thêm gì." : `Đã thêm ${add.data.products} dòng hàng và ${add.data.suppliers} nhà cung cấp.`)}</SuccessNote>
        <Button kind="secondary" disabled={add.isPending} onClick={() => window.confirm("Thêm dữ liệu mẫu vào phần mềm?") && add.mutate()}>
          {add.isPending ? "Đang thêm…" : "Thêm dữ liệu mẫu"}
        </Button>
      </div>
    </Panel>
  );
}
