import type { Metadata } from "next";
import { Debts } from "@/components/debts";

export const metadata: Metadata = { title: "Nợ nhà cung cấp" };

export default function Page() {
  return <Debts party="supplier" />;
}
