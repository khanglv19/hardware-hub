"use client";

import { useState } from "react";
import { addDays, date, money, shortMoney } from "@/lib/format";
import type { SalesDay } from "@/lib/types";

const HEIGHT = 220;
const TOP = 12;

/** Mốc trục tung tròn số: 1, 2 hoặc 5 lần lũy thừa của 10. */
function axis(max: number): number[] {
  if (max <= 0) return [0];
  const raw = max / 4;
  const power = 10 ** Math.floor(Math.log10(raw));
  const step = [1, 2, 5, 10].map((n) => n * power).find((n) => n >= raw)!;
  return Array.from({ length: Math.ceil(max / step) + 1 }, (_, i) => i * step);
}

/** Cột doanh thu từng ngày. Ngày không bán vẫn chiếm chỗ để thấy khoảng trống; số liệu đầy đủ nằm ở bảng bên dưới. */
export function SalesChart({ days, from, to, showProfit }: { days: SalesDay[]; from: string; to: string; showProfit: boolean }) {
  const [active, setActive] = useState<number | null>(null);
  const byDate = new Map(days.map((d) => [d.date, d]));
  const dates: string[] = [];
  for (let d = from; d <= to && dates.length < 400; d = addDays(d, 1)) dates.push(d);

  const ticks = axis(Math.max(0, ...days.map((d) => d.revenue)));
  const max = ticks.at(-1) || 1;
  const plot = HEIGHT - TOP;
  const labelEvery = Math.ceil(dates.length / 8);
  const selected = active === null ? null : dates[active];
  const day = selected ? byDate.get(selected) : undefined;

  return (
    <figure>
      <div className="flex">
        <div className="relative w-14 shrink-0 text-xs text-muted tabular-nums" style={{ height: HEIGHT }} aria-hidden>
          {ticks.map((t) => (
            <span key={t} className="absolute right-2 translate-y-1/2" style={{ bottom: (t / max) * plot }}>
              {shortMoney(t)}
            </span>
          ))}
        </div>
        <div className="relative min-w-0 flex-1" style={{ height: HEIGHT }} onPointerLeave={() => setActive(null)}>
          {ticks.map((t) => (
            <div key={t} aria-hidden className="absolute inset-x-0 border-t border-line" style={{ bottom: (t / max) * plot }} />
          ))}
          <ul className="absolute inset-0 flex">
            {dates.map((d, i) => {
              const row = byDate.get(d);
              const value = Math.max(0, row?.revenue ?? 0);
              return (
                <li key={d} className="flex h-full min-w-0 flex-1 items-end justify-center px-px">
                  <button
                    type="button"
                    aria-label={`${date(d)}: ${money(row?.revenue ?? 0)}`}
                    className="flex h-full w-full cursor-default items-end justify-center"
                    onPointerEnter={() => setActive(i)}
                    onPointerDown={() => setActive(i)}
                    onFocus={() => setActive(i)}
                    onBlur={() => setActive(null)}
                  >
                    <span className={`block w-full max-w-6 rounded-t-[4px] ${active === i ? "bg-steel-deep" : "bg-bar"}`} style={{ height: value === 0 ? 0 : Math.max(2, (value / max) * plot) }} />
                  </button>
                </li>
              );
            })}
          </ul>
          {selected && active !== null && (
            <div
              className="pointer-events-none absolute top-0 z-10 glass-edge rounded-xl border border-white px-3 py-2 text-sm whitespace-nowrap shadow-lg"
              style={active < dates.length / 2 ? { left: `calc(${((active + 1) / dates.length) * 100}% + 6px)` } : { right: `calc(${(1 - active / dates.length) * 100}% + 6px)` }}
            >
              <p className="font-semibold tabular-nums">{money(day?.revenue ?? 0)}</p>
              <p className="text-muted">{date(selected)}</p>
              <p className="text-muted">{day?.invoices ?? 0} hóa đơn</p>
              {showProfit && <p className="text-muted">Lãi gộp {money(day?.grossProfit ?? 0)}</p>}
            </div>
          )}
        </div>
      </div>
      <div className="ml-14 flex pt-1 text-xs text-muted tabular-nums" aria-hidden>
        {dates.map((d, i) => (
          <span key={d} className="min-w-0 flex-1 text-center">
            {i % labelEvery === 0 && <span className="inline-block -translate-x-0 whitespace-nowrap">{date(d).slice(0, 5)}</span>}
          </span>
        ))}
      </div>
    </figure>
  );
}
