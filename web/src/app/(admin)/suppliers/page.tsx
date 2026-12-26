import type { Metadata } from "next";
import { Suppliers } from "./suppliers";

export const metadata: Metadata = { title: "Nhà cung cấp" };

export default function Page() {
  return <Suppliers />;
}
