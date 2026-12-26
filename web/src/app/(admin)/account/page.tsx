import type { Metadata } from "next";
import { ChangePassword } from "./change-password";

export const metadata: Metadata = { title: "Đổi mật khẩu" };

export default function Page() {
  return <ChangePassword />;
}
