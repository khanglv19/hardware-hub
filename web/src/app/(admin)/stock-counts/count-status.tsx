import { Badge } from "@/components/ui";
import type { StockCountStatus } from "@/lib/types";

const states = { Counting: ["warning", "Đang đếm"], Approved: ["good", "Đã duyệt"], Cancelled: ["neutral", "Đã hủy"] } as const;

export function CountStatus({ status }: { status: StockCountStatus }) {
  const [kind, label] = states[status];
  return <Badge kind={kind}>{label}</Badge>;
}
