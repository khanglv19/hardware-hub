"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { DataTable } from "@/components/data-table";
import { Button, ErrorNote, PageHeader, Panel, SuccessNote } from "@/components/ui";
import { api } from "@/lib/api";
import { dateTime } from "@/lib/format";
import type { Backup, ReportCopyStatus } from "@/lib/types";

const fileName = (path: string) => path.split(/[\\/]/).pop();
const size = (bytes: number) => (bytes / 1024 / 1024).toLocaleString("vi-VN", { maximumFractionDigits: 1 }) + " MB";

export function Backups() {
  const queries = useQueryClient();
  const backups = useQuery({ queryKey: ["backups"], queryFn: () => api.get<Backup[]>("backups") });
  const run = useMutation({ mutationFn: () => api.post<Backup>("backups"), onSuccess: () => queries.invalidateQueries({ queryKey: ["backups"] }) });
  const copy = useQuery({ queryKey: ["report-copy"], queryFn: () => api.get<ReportCopyStatus>("report-copy"), refetchInterval: 15_000 });
  const send = useMutation({ mutationFn: () => api.post("report-copy"), onSuccess: () => setTimeout(() => queries.invalidateQueries({ queryKey: ["report-copy"] }), 3_000) });
  return (
    <>
      <PageHeader title="Sao lưu" description="Máy cửa hàng tự sao lưu theo chu kỳ trong Cài đặt. File nằm trên máy cửa hàng, nên thỉnh thoảng chép một bản ra USB để phòng khi hỏng máy.">
        <Button disabled={run.isPending} onClick={() => run.mutate()}>
          {run.isPending ? "Đang sao lưu…" : "Sao lưu ngay"}
        </Button>
      </PageHeader>
      <div className="space-y-4">
        <ErrorNote error={run.error} />
        <SuccessNote>{run.data && `Đã sao lưu vào ${run.data.path}.`}</SuccessNote>
        <Panel title="Các bản gần đây">
          <DataTable<Backup>
            label="Các bản sao lưu"
            rows={backups.data}
            error={backups.error}
            rowKey={(b) => b.path}
            empty="Chưa có bản sao lưu nào."
            columns={[
              { header: "Lúc", cell: (b) => <span className="font-medium">{dateTime(b.createdAt)}</span> },
              { header: "Tên file", wrap: true, cell: (b) => <span className="break-all">{fileName(b.path)}</span> },
              { header: "Dung lượng", right: true, cell: (b) => size(b.sizeBytes) },
            ]}
          />
        </Panel>
        <Panel
          title="Bản sao báo cáo trên cloud"
          action={
            copy.data?.enabled && (
              <Button kind="secondary" disabled={send.isPending} onClick={() => send.mutate()}>
                Gửi ngay
              </Button>
            )
          }
        >
          <ErrorNote error={copy.error ?? send.error ?? copy.data?.error} />
          {copy.data && (
            <p className="text-sm text-muted">
              {!copy.data.enabled
                ? "Chưa bật. Khi bật, chủ cửa hàng xem được báo cáo từ xa cả lúc máy này tắt."
                : copy.data.lastSentAt
                  ? `Gửi lần cuối lúc ${dateTime(copy.data.lastSentAt)}. Tự gửi mỗi 15 phút và sau khi kết toán.`
                  : "Chưa gửi được lần nào từ khi máy chủ chạy."}
            </p>
          )}
        </Panel>
      </div>
    </>
  );
}
