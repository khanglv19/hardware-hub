import type { Metadata } from "next";
import { Invoices } from "./invoices";

export const metadata: Metadata = { title: "Hóa đơn" };

export default function Page() {
  return <Invoices />;
}
