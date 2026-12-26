import type { Metadata } from "next";
import { NewPurchase } from "./new-purchase";

export const metadata: Metadata = { title: "Lập phiếu nhập" };

export default function Page() {
  return <NewPurchase />;
}
