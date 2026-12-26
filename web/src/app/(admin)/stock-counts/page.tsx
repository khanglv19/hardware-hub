import type { Metadata } from "next";
import { StockCounts } from "./stock-counts";

export const metadata: Metadata = { title: "Kiểm kho" };

export default function Page() {
  return <StockCounts />;
}
