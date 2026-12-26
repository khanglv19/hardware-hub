"use client";

import { addDays, monthStart, todayIso } from "@/lib/format";
import { inputClass } from "./ui";

export interface Range {
  from: string;
  to: string;
}

const presets: { label: string; range: (today: string) => Range }[] = [
  { label: "Hôm nay", range: (t) => ({ from: t, to: t }) },
  { label: "7 ngày", range: (t) => ({ from: addDays(t, -6), to: t }) },
  { label: "30 ngày", range: (t) => ({ from: addDays(t, -29), to: t }) },
  { label: "Tháng này", range: (t) => ({ from: monthStart(t), to: t }) },
  {
    label: "Tháng trước",
    range: (t) => {
      const last = addDays(monthStart(t), -1);
      return { from: monthStart(last), to: last };
    },
  },
];

export function DateRange({ value, onChange }: { value: Range; onChange: (range: Range) => void }) {
  const today = todayIso();
  return (
    <div className="flex flex-wrap items-center gap-2">
      <div className="flex flex-wrap rounded border border-line bg-white p-0.5" role="group" aria-label="Chọn nhanh khoảng ngày">
        {presets.map((p) => {
          const range = p.range(today);
          const active = range.from === value.from && range.to === value.to;
          return (
            <button key={p.label} type="button" aria-pressed={active} onClick={() => onChange(range)} className={`min-h-9 rounded-sm px-3 text-sm ${active ? "bg-steel font-medium text-white" : "hover:bg-steel-wash"}`}>
              {p.label}
            </button>
          );
        })}
      </div>
      <div className="flex items-center gap-2 text-sm">
        <input type="date" aria-label="Từ ngày" className={`${inputClass} w-auto min-w-0 flex-1 px-2`} value={value.from} max={value.to} onChange={(e) => e.target.value && onChange({ from: e.target.value, to: e.target.value > value.to ? e.target.value : value.to })} />
        đến
        <input type="date" aria-label="Đến ngày" className={`${inputClass} w-auto min-w-0 flex-1 px-2`} value={value.to} min={value.from} onChange={(e) => e.target.value && onChange({ from: e.target.value < value.from ? e.target.value : value.from, to: e.target.value })} />
      </div>
    </div>
  );
}
