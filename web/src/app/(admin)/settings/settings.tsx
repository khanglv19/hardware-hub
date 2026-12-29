"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { ActionBar, Button, Checkbox, ErrorNote, MoneyField, PageHeader, Panel, SuccessNote, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import type { Settings } from "@/lib/types";
import { useUnsavedWarning } from "@/lib/unsaved";

export function SettingsPage() {
  const settings = useQuery({ queryKey: ["settings"], queryFn: () => api.get<Settings>("settings"), refetchOnWindowFocus: false });
  return (
    <>
      <PageHeader title="Cài đặt" description="Áp dụng cho cả quầy và web. Máy in và khổ giấy chọn ngay trên máy tính tiền." />
      <ErrorNote error={settings.error} />
      {settings.data && <SettingsForm saved={settings.data} />}
    </>
  );
}

const count = (text: string) => Number(text.replace(/\D/g, "").slice(0, 6));

function SettingsForm({ saved }: { saved: Settings }) {
  const queries = useQueryClient();
  const [store, setStore] = useState(saved.store);
  const [backup, setBackup] = useState(saved.backup);
  const dirty = JSON.stringify({ store, backup }) !== JSON.stringify(saved);
  useUnsavedWarning(dirty);
  const save = useMutation({
    // Gửi đủ mọi trường: máy chủ ghi đè cả bộ, trường nào thiếu sẽ về mặc định
    mutationFn: () => api.put<Settings>("settings", { store, backup }),
    onSuccess: (updated) => {
      queries.setQueryData(["settings"], updated);
      setStore(updated.store);
      setBackup(updated.backup);
      for (const key of ["products", "product", "shifts"]) void queries.invalidateQueries({ queryKey: [key] });
    },
  });
  const set = (change: Partial<Settings["store"]>) => {
    save.reset();
    setStore((s) => ({ ...s, ...change }));
  };
  const text = (field: "address" | "phone" | "bankInfo") => ({ value: store[field] ?? "", onChange: (v: string) => set({ [field]: v || null }) });
  const amount = (field: "roundingUnit" | "priceRoundingThreshold" | "priceUnitAbove" | "priceUnitBelow" | "cashFloat" | "flagVarianceAmount") => ({ value: store[field], onChange: (v: number | null) => set({ [field]: v ?? 0 }) });
  const setCopies = (change: Partial<Settings["backup"]>) => {
    save.reset();
    setBackup((b) => ({ ...b, ...change }));
  };

  return (
    <form
      className="space-y-4"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate();
      }}
    >
      <Panel title="Thông tin in trên chứng từ">
        <div className="grid gap-4 sm:grid-cols-2">
          <TextField label="Tên cửa hàng" required maxLength={200} value={store.name} onChange={(name) => set({ name })} />
          <TextField label="Số điện thoại" maxLength={50} {...text("phone")} />
          <TextField label="Địa chỉ" className="sm:col-span-2" maxLength={300} {...text("address")} />
          <TextField label="Tài khoản ngân hàng" maxLength={300} {...text("bankInfo")} />
          <TextField label="Lời cuối hóa đơn" maxLength={300} value={store.invoiceFooter} onChange={(invoiceFooter) => set({ invoiceFooter })} />
        </div>
      </Panel>
      <Panel title="Giá bán và làm tròn">
        <div className="grid items-end gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <MoneyField label="Đơn giá từ mức này trở lên" required {...amount("priceRoundingThreshold")} />
          <MoneyField label="thì làm tròn đến" required {...amount("priceUnitAbove")} />
          <MoneyField label="Đơn giá thấp hơn, làm tròn đến" required {...amount("priceUnitBelow")} />
          <MoneyField label="Tổng hóa đơn làm tròn đến" required {...amount("roundingUnit")} />
        </div>
      </Panel>
      <Panel title="Quầy và công nợ">
        <div className="grid gap-4 sm:grid-cols-2">
          <MoneyField label="Tiền dự phòng để lại trong két" hint="Tiền lẻ để thối lúc mở ca" required {...amount("cashFloat")} />
          <TextField label="Số ngày khách được nợ" hint="Dùng cho khách không đặt riêng" inputMode="numeric" required value={String(store.defaultCustomerDebtDays)} onChange={(v) => set({ defaultCustomerDebtDays: count(v) })} />
        </div>
        <Checkbox label="Cho bán khi trên sổ đã hết hàng" checked={store.allowNegativeStock} onChange={(allowNegativeStock) => set({ allowNegativeStock })} />
      </Panel>
      <Panel title="Đánh dấu ca cần xem lại">
        <div className="grid items-end gap-4 sm:grid-cols-3">
          <MoneyField label="Tiền lệch từ" required {...amount("flagVarianceAmount")} />
          <TextField label="Số lần xóa hàng từ" inputMode="numeric" required value={String(store.flagRemovalCount)} onChange={(v) => set({ flagRemovalCount: count(v) })} />
          <TextField label="Trả hàng sau khi bán trong vòng (phút)" inputMode="numeric" required value={String(store.flagQuickReturnMinutes)} onChange={(v) => set({ flagQuickReturnMinutes: count(v) })} />
        </div>
      </Panel>
      <Panel title="Tự sao lưu">
        <div className="grid items-end gap-4 sm:grid-cols-3">
          <TextField label="Thư mục trên máy cửa hàng" required maxLength={260} value={backup.folder} onChange={(folder) => setCopies({ folder })} />
          <TextField label="Mỗi bao nhiêu giờ" inputMode="numeric" required value={String(backup.intervalHours)} onChange={(v) => setCopies({ intervalHours: count(v) })} />
          <TextField label="Giữ bản cũ bao nhiêu ngày" inputMode="numeric" required value={String(backup.keepDays)} onChange={(v) => setCopies({ keepDays: count(v) })} />
        </div>
      </Panel>
      <ActionBar notes={<ErrorNote error={save.error} />}>
        <Button type="submit" disabled={!dirty || save.isPending}>
          {save.isPending ? "Đang lưu…" : "Lưu cài đặt"}
        </Button>
        {dirty ? <p>Có thay đổi chưa lưu.</p> : save.isSuccess ? <SuccessNote>Đã lưu cài đặt.</SuccessNote> : <p className="text-muted">Sửa ô nào cũng chỉ áp dụng sau khi lưu.</p>}
      </ActionBar>
    </form>
  );
}
