import type { Metadata } from "next";
import { DataExchange } from "./data";

export const metadata: Metadata = { title: "Nhập, xuất Excel" };

export default function Page() {
  return <DataExchange />;
}
