import type { Metadata } from "next";
import { Promotions } from "./promotions";

export const metadata: Metadata = { title: "Khuyến mãi" };

export default function Page() {
  return <Promotions />;
}
