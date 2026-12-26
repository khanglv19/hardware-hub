import type { Metadata } from "next";
import { Backups } from "./backups";

export const metadata: Metadata = { title: "Sao lưu" };

export default function Page() {
  return <Backups />;
}
