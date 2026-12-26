"use client";

import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { Button, ErrorNote, PageHeader, Panel, SuccessNote, TextField } from "@/components/ui";
import { api } from "@/lib/api";

const EMPTY = { current: "", next: "", again: "" };

export function ChangePassword() {
  const [form, setForm] = useState(EMPTY);
  const mismatch = form.again !== "" && form.next !== form.again;
  const change = useMutation({
    mutationFn: () => api.put("session/password", { currentPassword: form.current, newPassword: form.next }),
    onSuccess: () => setForm(EMPTY),
  });
  return (
    <>
      <PageHeader title="Đổi mật khẩu" description="Đổi xong, các máy khác đang đăng nhập bằng tài khoản này sẽ phải đăng nhập lại." />
      <Panel className="max-w-md">
        <form
          className="space-y-4"
          onSubmit={(e) => {
            e.preventDefault();
            if (!mismatch) change.mutate();
          }}
        >
          <TextField label="Mật khẩu hiện tại" type="password" autoComplete="current-password" required value={form.current} onChange={(current) => setForm({ ...form, current })} />
          <TextField label="Mật khẩu mới" type="password" autoComplete="new-password" required value={form.next} onChange={(next) => setForm({ ...form, next })} />
          <TextField label="Nhập lại mật khẩu mới" type="password" autoComplete="new-password" required value={form.again} onChange={(again) => setForm({ ...form, again })} />
          <ErrorNote error={mismatch ? "Hai lần nhập mật khẩu mới chưa giống nhau." : change.error} />
          <SuccessNote>{change.isSuccess && form === EMPTY && "Đã đổi mật khẩu."}</SuccessNote>
          <Button type="submit" disabled={change.isPending || mismatch}>
            Đổi mật khẩu
          </Button>
        </form>
      </Panel>
    </>
  );
}
