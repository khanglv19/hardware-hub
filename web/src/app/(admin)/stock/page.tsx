import type { Metadata } from "next";
import { Stock } from "./stock";

export const metadata: Metadata = { title: "Tồn kho" };

export default function Page() {
  return <Stock />;
}
