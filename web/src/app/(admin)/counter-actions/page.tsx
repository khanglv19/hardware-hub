import type { Metadata } from "next";
import { CounterActions } from "./counter-actions";

export const metadata: Metadata = { title: "Nhật ký tại quầy" };

export default function Page() {
  return <CounterActions />;
}
