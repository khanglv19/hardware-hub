import type { Metadata } from "next";
import { ReportCopy } from "./report-copy";

export const metadata: Metadata = { title: "Bản sao báo cáo" };

export default function CopyPage() {
  return <ReportCopy />;
}
