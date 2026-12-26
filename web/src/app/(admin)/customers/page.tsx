import type { Metadata } from "next";
import { Customers } from "./customers";

export const metadata: Metadata = { title: "Khách hàng" };

export default function Page() {
  return <Customers />;
}
