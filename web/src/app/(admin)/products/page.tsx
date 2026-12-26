import type { Metadata } from "next";
import { Products } from "./products";

export const metadata: Metadata = { title: "Hàng và giá bán" };

export default function Page() {
  return <Products />;
}
