"use client";

import { CalendarDays } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { date, parseDate } from "@/lib/format";
import { inputClass } from "./ui";

type Props = Omit<React.ComponentProps<"input">, "value" | "onChange" | "min" | "max"> & { value: string; onChange: (iso: string) => void; min?: string; max?: string };

/** Ô ngày luôn hiện ngày/tháng/năm. Ô ngày có sẵn của trình duyệt đi theo ngôn ngữ của máy, nên có máy hiện tháng trước ngày. */
export function DateInput({ value, onChange, min, max, className = "", ...props }: Props) {
  // null là đang hiện giá trị đã chọn; có chữ là đang gõ dở
  const [typing, setTyping] = useState<string | null>(null);
  const input = useRef<HTMLInputElement>(null);
  const picker = useRef<HTMLInputElement>(null);
  const parsed = typing === null ? value : parseDate(typing);
  const problem = parsed === null ? "Gõ ngày/tháng/năm, ví dụ 05/12/2026." : min && parsed < min ? `Chọn từ ngày ${date(min)} trở đi.` : max && parsed > max ? `Chọn đến ngày ${date(max)}.` : "";
  useEffect(() => input.current?.setCustomValidity(problem), [problem]);

  const take = (text: string) => {
    const iso = parseDate(text);
    if (!iso || (min && iso < min) || (max && iso > max)) return false;
    if (iso !== value) onChange(iso);
    return true;
  };

  return (
    <span className={`relative block ${className}`}>
      <input
        ref={input}
        inputMode="numeric"
        autoComplete="off"
        placeholder="ngày/tháng/năm"
        className={`${inputClass} pr-9 tabular-nums`}
        value={typing ?? date(value)}
        aria-invalid={problem !== ""}
        title={problem || undefined}
        onChange={(e) => {
          setTyping(e.target.value);
          // Đang gõ "05/12/20" thì chưa biết là năm 2020 hay 2026, nên chờ đủ bốn số
          if (/\d{4}$/.test(e.target.value)) take(e.target.value);
        }}
        onKeyDown={(e) => e.key === "Enter" && typing !== null && take(typing) && setTyping(null)}
        onBlur={() => typing !== null && take(typing) && setTyping(null)}
        {...props}
      />
      <input ref={picker} type="date" tabIndex={-1} aria-hidden className="pointer-events-none absolute inset-0 opacity-0" value={value} min={min} max={max} onChange={(e) => { if (e.target.value) { setTyping(null); onChange(e.target.value); } }} />
      <button type="button" aria-label="Mở lịch" className="absolute inset-y-0 right-0 grid w-9 place-items-center rounded-r-xl text-muted hover:text-steel" onClick={() => picker.current?.showPicker()}>
        <CalendarDays aria-hidden className="size-4" />
      </button>
    </span>
  );
}
