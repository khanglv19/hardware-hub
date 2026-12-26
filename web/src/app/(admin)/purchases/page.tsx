import type { Metadata } from "next";
import { Purchases } from "./purchases";

export const metadata: Metadata = { title: "Nhập hàng" };

export default function Page() {
  return <Purchases />;
}
