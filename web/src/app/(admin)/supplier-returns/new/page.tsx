import type { Metadata } from "next";
import { NewReturn } from "./new-return";

export const metadata: Metadata = { title: "Lập phiếu trả nhà cung cấp" };

export default function Page() {
  return <NewReturn />;
}
