"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useRouter, useSearchParams } from "next/navigation";
import { useState } from "react";
import { CopyHint } from "@/components/copy-hint";
import { Button, ErrorNote, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { SESSION_KEY } from "@/lib/session";
import type { User } from "@/lib/types";

export function LoginForm() {
  const router = useRouter();
  const queries = useQueryClient();
  const next = useSearchParams().get("next");
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const setup = useQuery({ queryKey: ["setup"], queryFn: () => api.get<{ required: boolean }>("setup") });

  const signIn = useMutation({
    mutationFn: () => api.post<User>("session/web", { username, password }),
    onSuccess: (user) => {
      queries.clear();
      queries.setQueryData(SESSION_KEY, user);
      // Chỉ quay lại trang trong web này, không theo địa chỉ lạ gắn vào liên kết
      router.replace(next && /^\/(?![/\\])/.test(next) ? next : "/");
    },
  });

  if (setup.data?.required) {
    return <p className="text-muted">Chưa có tài khoản quản trị. Hãy mở app tính tiền trên máy cửa hàng để tạo tài khoản đầu tiên, rồi đăng nhập ở đây.</p>;
  }
  return (
    <form
      className="w-full space-y-4"
      onSubmit={(e) => {
        e.preventDefault();
        signIn.mutate();
      }}
    >
      <h1 className="narrow text-2xl font-semibold">Đăng nhập</h1>
      <TextField label="Tên đăng nhập" value={username} onChange={setUsername} autoComplete="username" autoCapitalize="none" autoFocus required />
      <TextField label="Mật khẩu" type="password" value={password} onChange={setPassword} autoComplete="current-password" required />
      <ErrorNote error={signIn.error ?? setup.error} />
      <CopyHint error={signIn.error ?? setup.error} />
      <Button type="submit" className="w-full" disabled={signIn.isPending}>
        {signIn.isPending ? "Đang đăng nhập…" : "Đăng nhập"}
      </Button>
    </form>
  );
}
