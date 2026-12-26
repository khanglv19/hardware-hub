import type { Metadata } from "next";
import { Aging } from "./aging";

export const metadata: Metadata = { title: "Tuổi nợ" };

export default function Page() {
  return <Aging />;
}
