"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { ActionBar, Button, Checkbox, ErrorNote, MoneyField, SelectField, Sheet, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { money, TIERS } from "@/lib/format";
import { useCan } from "@/lib/session";
import type { Customer, CustomerProject, PriceTier } from "@/lib/types";

const orNull = (text: string) => text.trim() || null;

export function CustomerSheet({ customer, onClose, onSaved }: { customer: Customer | null; onClose: () => void; onSaved: (name: string) => void }) {
  const queries = useQueryClient();
  const can = useCan();
  const canSetLimit = can("ApproveOverCreditLimit") || can("ManageProducts");
  const [initial] = useState(() => ({
    code: customer?.code ?? "",
    name: customer?.name ?? "",
    phone: customer?.phone ?? "",
    address: customer?.address ?? "",
    tier: customer?.tier ?? ("Retail" as PriceTier),
    creditLimit: customer?.creditLimit ?? (0 as number | null),
    maxDebtDays: customer ? String(customer.maxDebtDays ?? "") : canSetLimit ? "30" : "",
    note: customer?.note ?? "",
    isActive: customer?.isActive ?? true,
  }));
  const [form, setForm] = useState(initial);
  const [projectDirty, setProjectDirty] = useState(false);
  const set = (change: Partial<typeof form>) => setForm((f) => ({ ...f, ...change }));
  const walkIn = customer?.isWalkIn ?? false;

  const save = useMutation({
    mutationFn: () => {
      const body = {
        code: orNull(form.code),
        name: form.name.trim(),
        phone: orNull(form.phone),
        address: orNull(form.address),
        tier: form.tier,
        creditLimit: form.creditLimit ?? 0,
        maxDebtDays: Number(form.maxDebtDays) || null,
        note: orNull(form.note),
        isActive: form.isActive,
      };
      return customer ? api.put(`customers/${customer.id}`, body) : api.post("customers", body);
    },
    onSuccess: async () => {
      await queries.invalidateQueries({ queryKey: ["customers"] });
      onSaved(form.name.trim());
    },
  });

  return (
    <Sheet title={customer ? customer.name : "Thêm khách"} dirty={(form !== initial && !save.isSuccess) || projectDirty} onClose={onClose}>
      <form
        className="space-y-4"
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        {customer && customer.currentDebt > 0 && <p className="text-sm">Đang nợ {money(customer.currentDebt)}.</p>}
        {walkIn && <p className="text-sm text-muted">Đây là khách lẻ dùng chung cho khách mua không lấy tên, nên không có nhóm giá và hạn mức nợ riêng.</p>}
        <div className="grid gap-4 sm:grid-cols-2">
          <TextField label="Tên khách" required maxLength={200} value={form.name} onChange={(name) => set({ name })} />
          <TextField label="Mã khách" disabled={customer !== null} hint={customer ? undefined : "Bỏ trống để tự cấp"} value={form.code} onChange={(code) => set({ code })} />
          <TextField label="Điện thoại" type="tel" value={form.phone} onChange={(phone) => set({ phone })} />
          <TextField label="Địa chỉ" value={form.address} onChange={(address) => set({ address })} />
        </div>
        {!walkIn && (
          <div className="grid gap-4 sm:grid-cols-3">
            <SelectField label="Nhóm giá" value={form.tier} onChange={(tier) => set({ tier: tier as PriceTier })} options={TIERS} />
            <MoneyField label="Hạn mức nợ" hint="Bằng 0 là không cho nợ" disabled={!canSetLimit} value={form.creditLimit} onChange={(creditLimit) => set({ creditLimit })} />
            <TextField label="Số ngày được nợ" inputMode="numeric" disabled={!canSetLimit} hint="Bỏ trống thì theo mức chung" pattern="[0-9]*" value={form.maxDebtDays} onChange={(maxDebtDays) => set({ maxDebtDays })} />
          </div>
        )}
        <TextField label="Ghi chú" maxLength={1000} value={form.note} onChange={(note) => set({ note })} />
        {customer && !walkIn && <Checkbox label="Đang giao dịch" checked={form.isActive} onChange={(isActive) => set({ isActive })} />}
        <ActionBar notes={<ErrorNote error={save.error} />}>
          <Button type="submit" disabled={form === initial || save.isPending}>
            {save.isPending ? "Đang lưu…" : "Lưu khách"}
          </Button>
        </ActionBar>
      </form>
      {customer && !walkIn && <Projects customerId={customer.id} onDirty={setProjectDirty} />}
    </Sheet>
  );
}

function Projects({ customerId, onDirty }: { customerId: string; onDirty: (dirty: boolean) => void }) {
  const queries = useQueryClient();
  const [name, setName] = useState("");
  const [address, setAddress] = useState("");
  const key = ["customer-projects", customerId];
  const projects = useQuery({ queryKey: key, queryFn: () => api.get<CustomerProject[]>(`customers/${customerId}/projects`) });
  const add = useMutation({
    mutationFn: () => api.post(`customers/${customerId}/projects`, { name: name.trim(), address: orNull(address) }),
    onSuccess: () => {
      setName("");
      setAddress("");
      onDirty(false);
      void queries.invalidateQueries({ queryKey: key });
    },
  });
  return (
    <section className="mt-8 border-t border-line pt-5">
      <h3 className="font-semibold">Công trình</h3>
      <p className="text-sm text-muted">Để tách nợ của một khách theo từng nơi giao hàng.</p>
      <ErrorNote error={projects.error} />
      <ul className="my-3 divide-y divide-line text-sm">
        {projects.data?.map((p) => (
          <li key={p.id} className="py-2">
            {p.name}
            {p.address && <span className="block text-muted">{p.address}</span>}
          </li>
        ))}
      </ul>
      <form
        className="space-y-3"
        onSubmit={(e) => {
          e.preventDefault();
          add.mutate();
        }}
      >
        <div className="grid gap-3 sm:grid-cols-2">
          <TextField label="Tên công trình mới" required value={name} onChange={(v) => { setName(v); onDirty(v !== ""); }} />
          <TextField label="Địa chỉ công trình" value={address} onChange={setAddress} />
        </div>
        <ErrorNote error={add.error} />
        <Button type="submit" kind="secondary" disabled={add.isPending}>
          Thêm công trình
        </Button>
      </form>
    </section>
  );
}
