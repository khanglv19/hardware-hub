import { money } from "./format";
import type { ShiftReview } from "./types";

/** Diễn giải các dấu hiệu bất thường của một ca, kèm con số để biết mức độ. */
export function shiftFlags(shift: ShiftReview): string[] {
  const flags = shift.flags.split(", ");
  const variance = shift.variance ?? 0;
  return [
    flags.includes("CashVariance") && `${variance < 0 ? "Thiếu" : "Thừa"} ${money(Math.abs(variance))}`,
    flags.includes("ManyRemovals") && `Xóa ${shift.removals} lần`,
    flags.includes("QuickReturn") && `Trả hàng ngay sau khi bán: ${shift.quickReturns}`,
  ].filter((f) => f !== false);
}
