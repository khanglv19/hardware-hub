import type { Metadata } from "next";
import { SupplierReturns } from "./supplier-returns";

export const metadata: Metadata = { title: "Trả nhà cung cấp" };

export default function Page() {
  return <SupplierReturns />;
}
