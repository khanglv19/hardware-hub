import type { Metadata } from "next";
import { AuditLog } from "./audit-log";

export const metadata: Metadata = { title: "Nhật ký thao tác" };

export default function Page() {
  return <AuditLog />;
}
