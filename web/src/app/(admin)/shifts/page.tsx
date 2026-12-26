import type { Metadata } from "next";
import { Shifts } from "./shifts";

export const metadata: Metadata = { title: "Các ca bán hàng" };

export default function Page() {
  return <Shifts />;
}
