import type { Metadata } from "next";
import { CountPage } from "./count-page";

export const metadata: Metadata = { title: "Phiếu kiểm kho" };

export default function Page() {
  return <CountPage />;
}
