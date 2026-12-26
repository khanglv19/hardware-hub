import type { Metadata } from "next";
import { Sales } from "./sales";

export const metadata: Metadata = { title: "Doanh thu và lãi" };

export default function Page() {
  return <Sales />;
}
