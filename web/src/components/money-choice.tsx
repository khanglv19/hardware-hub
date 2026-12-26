import { useQuery } from "@tanstack/react-query";
import { useId } from "react";
import { api } from "@/lib/api";
import { dateTime } from "@/lib/format";
import type { MoneySource, OpenShift } from "@/lib/types";
import { ErrorNote } from "./ui";

/** Tiền đi đường nào: chưa chọn, chuyển khoản, tiền mặt ngoài két, hoặc id của ca có két. */
export type MoneyChoice = "" | "transfer" | "other" | (string & {});

export const moneySource = (choice: MoneyChoice): MoneySource | null => (choice === "" || choice === "transfer" ? null : choice === "other" ? "Other" : "Drawer");
export const moneyShift = (choice: MoneyChoice): string | null => (moneySource(choice) === "Drawer" ? choice : null);
export const moneyMethod = (choice: MoneyChoice) => (choice === "transfer" ? "BankTransfer" : "Cash");

interface Props {
  legend: string;
  value: MoneyChoice;
  onChange: (value: MoneyChoice) => void;
  /** Tiền vào thay vì tiền ra. */
  incoming?: boolean;
  /** Cho chọn chuyển khoản. */
  transfer?: boolean;
}

/** Tiền chi, hoàn hoặc nhận trên web phải nói rõ có qua két của ca nào không, vì kết toán chỉ tính tiền trong két. */
export function MoneyChoiceField({ legend, value, onChange, incoming, transfer }: Props) {
  const name = useId();
  const shifts = useQuery({ queryKey: ["shifts", "open"], queryFn: () => api.get<OpenShift[]>("shifts/open"), staleTime: 0 });
  const cash = transfer ? "Tiền mặt, " : "";
  const options = [
    ...(shifts.data ?? []).map((s) => ({ value: s.shiftId, label: `${cash}${incoming ? "bỏ vào " : ""}két ca của ${s.cashierName}, mở ${dateTime(s.openedAt)}` })),
    { value: "other", label: `${cash}${incoming ? "không bỏ vào két" : "nguồn khác, không lấy từ két"}` },
    ...(transfer ? [{ value: "transfer", label: "Chuyển khoản" }] : []),
  ];
  return (
    <fieldset className="text-sm">
      <legend className="mb-1 font-medium">{legend}</legend>
      <ErrorNote error={shifts.error} />
      {options.map((o) => (
        <label key={o.value} className="flex min-h-10 items-center gap-2">
          <input type="radio" name={name} className="size-4 shrink-0 accent-steel" value={o.value} required checked={value === o.value} onChange={() => onChange(o.value)} />
          <span className="first-letter:uppercase">{o.label}</span>
        </label>
      ))}
      <p className="text-muted">{incoming ? "Chỉ tiền bỏ vào két mới cộng vào kết toán của thu ngân." : "Chỉ tiền lấy từ két mới trừ vào kết toán của thu ngân."}</p>
    </fieldset>
  );
}
