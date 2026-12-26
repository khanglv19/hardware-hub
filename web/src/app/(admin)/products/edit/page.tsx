import type { Metadata } from "next";
import { ProductPage } from "./product-page";

export const metadata: Metadata = { title: "Sửa hàng hóa" };

export default function Page() {
  return <ProductPage />;
}
