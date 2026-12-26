import type { Metadata } from "next";
import { Users } from "./users";

export const metadata: Metadata = { title: "Người dùng" };

export default function Page() {
  return <Users />;
}
