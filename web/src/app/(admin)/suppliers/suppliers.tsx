"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { DataTable, RowButton } from "@/components/data-table";
import { ActionBar, Badge, Button, Checkbox, ErrorNote, PageHeader, Panel, SearchBox, Sheet, SuccessNote, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { moneyOrDash } from "@/lib/format";
import { useDebounced } from "@/lib/hooks";
import type { Supplier } from "@/lib/types";

export function Suppliers() {
  const [search, setSearch] = useState("");
  const [includeInactive, setIncludeInactive] = useState(false);
  const [editing, setEditing] = useState<Supplier | "new" | null>(null);
  const [saved, setSaved] = useState("");
  const filter = { search: useDebounced(search), includeInactive, take: 500 };
  const suppliers = useQuery({ queryKey: ["suppliers", filter], queryFn: () => api.get<Supplier[]>("suppliers", filter), placeholderData: keepPreviousData });
  const open = (supplier: Supplier | "new") => {
    setSaved("");
    setEditing(supplier);
  };

  return (
    <>
      <PageHeader title="Nhà cung cấp">
        <Button onClick={() => open("new")}>
          <Plus aria-hidden className="size-4" />
          Thêm nhà cung cấp
        </Button>
      </PageHeader>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <SearchBox label="Tìm theo tên, mã hoặc số điện thoại" value={search} onChange={setSearch} />
        <Checkbox boxed label="Kể cả nơi ngừng giao dịch" checked={includeInactive} onChange={setIncludeInactive} />
      </div>
      <div className="space-y-4">
        <SuccessNote>{saved && `Đã lưu nhà cung cấp ${saved}.`}</SuccessNote>
        <Panel>
          <DataTable<Supplier>
            label="Danh sách nhà cung cấp"
            rows={suppliers.data}
            error={suppliers.error}
            busy={suppliers.isPlaceholderData}
            rowKey={(s) => s.id}
            empty="Không tìm thấy nhà cung cấp nào."
            columns={[
              {
                header: "Tên",
                wrap: true,
                cell: (s) => (
                  <>
                    <RowButton onClick={() => open(s)}>{s.name}</RowButton> {!s.isActive && <Badge>Ngừng giao dịch</Badge>}
                    <span className="block text-muted">{s.code}</span>
                  </>
                ),
              },
              { header: "Điện thoại", hideBelow: "sm", cell: (s) => s.phone },
              { header: "Địa chỉ", hideBelow: "lg", wrap: true, cell: (s) => s.address },
              { header: "Cửa hàng còn nợ", right: true, cell: (s) => moneyOrDash(s.payable) },
            ]}
          />
        </Panel>
      </div>
      {editing && (
        <SupplierSheet
          supplier={editing === "new" ? null : editing}
          onClose={() => setEditing(null)}
          onSaved={(name) => {
            setEditing(null);
            setSaved(name);
          }}
        />
      )}
    </>
  );
}

const orNull = (text: string) => text.trim() || null;

function SupplierSheet({ supplier, onClose, onSaved }: { supplier: Supplier | null; onClose: () => void; onSaved: (name: string) => void }) {
  const queries = useQueryClient();
  const [initial] = useState(() => ({
    code: supplier?.code ?? "",
    name: supplier?.name ?? "",
    phone: supplier?.phone ?? "",
    address: supplier?.address ?? "",
    note: supplier?.note ?? "",
    isActive: supplier?.isActive ?? true,
  }));
  const [form, setForm] = useState(initial);
  const set = (change: Partial<typeof form>) => setForm((f) => ({ ...f, ...change }));
  const save = useMutation({
    mutationFn: () => {
      const body = { code: orNull(form.code), name: form.name.trim(), phone: orNull(form.phone), address: orNull(form.address), note: orNull(form.note), isActive: form.isActive };
      return supplier ? api.put(`suppliers/${supplier.id}`, body) : api.post("suppliers", body);
    },
    onSuccess: async () => {
      await queries.invalidateQueries({ queryKey: ["suppliers"] });
      onSaved(form.name.trim());
    },
  });
  return (
    <Sheet title={supplier ? supplier.name : "Thêm nhà cung cấp"} dirty={form !== initial && !save.isSuccess} onClose={onClose}>
      <form
        className="space-y-4"
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        <TextField label="Tên nhà cung cấp" required maxLength={200} value={form.name} onChange={(name) => set({ name })} />
        <TextField label="Mã" disabled={supplier !== null} hint={supplier ? undefined : "Bỏ trống để tự cấp"} value={form.code} onChange={(code) => set({ code })} />
        <TextField label="Điện thoại" type="tel" value={form.phone} onChange={(phone) => set({ phone })} />
        <TextField label="Địa chỉ" value={form.address} onChange={(address) => set({ address })} />
        <TextField label="Ghi chú" maxLength={1000} value={form.note} onChange={(note) => set({ note })} />
        {supplier && <Checkbox label="Đang giao dịch" checked={form.isActive} onChange={(isActive) => set({ isActive })} />}
        <ActionBar notes={<ErrorNote error={save.error} />}>
          <Button type="submit" disabled={form === initial || save.isPending}>
            {save.isPending ? "Đang lưu…" : "Lưu nhà cung cấp"}
          </Button>
        </ActionBar>
      </form>
    </Sheet>
  );
}
