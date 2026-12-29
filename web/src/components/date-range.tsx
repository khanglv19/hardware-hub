"use client";

import { addDays, monthStart, todayIso } from "@/lib/format";
import { DateInput } from "./date-field";
import { segmentClass, segmentsClass } from "./segments";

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
  // Ngày 1 hay ngày 30 thì hai nút có thể ra cùng một khoảng: chỉ sáng nút đầu
  const active = presets.findIndex((p) => {
    const range = p.range(today);
    return range.from === value.from && range.to === value.to;
  });
  return (
    <div className="flex max-w-full flex-wrap items-center gap-2">
      <div className={segmentsClass} role="group" aria-label="Chọn nhanh khoảng ngày">
        {presets.map((p, index) => (
          <button key={p.label} type="button" aria-pressed={index === active} onClick={() => onChange(p.range(today))} className={segmentClass(index === active)}>
            {p.label}
          </button>
        ))}
      </div>
      <div className="flex items-center gap-2 text-sm">
        <DateInput aria-label="Từ ngày" className="w-34" value={value.from} onChange={(from) => onChange({ from, to: from > value.to ? from : value.to })} />
        đến
        <DateInput aria-label="Đến ngày" className="w-34" value={value.to} onChange={(to) => onChange({ from: to < value.from ? to : value.from, to })} />
      </div>
    </div>
  );
}
