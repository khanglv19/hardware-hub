import type { Metadata } from "next";
import { BulkPrices } from "./bulk-prices";

export const metadata: Metadata = { title: "Đổi giá hàng loạt" };

export default function Page() {
  return <BulkPrices />;
}
