import type { Metadata } from "next";
import { Debts } from "@/components/debts";

export const metadata: Metadata = { title: "Khách nợ" };

export default function Page() {
  return <Debts party="customer" />;
}
