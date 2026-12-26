import type { Metadata } from "next";
import { Returns } from "./returns";

export const metadata: Metadata = { title: "Khách trả hàng" };

export default function Page() {
  return <Returns />;
}
