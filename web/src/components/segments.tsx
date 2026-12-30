export const segmentsClass = "glass-control no-scrollbar inline-flex max-w-full overflow-x-auto rounded-xl border border-white/80 p-1 shadow-sm";
export const segmentClass = (active: boolean) => `min-h-8 shrink-0 rounded-lg px-3 text-sm whitespace-nowrap ${active ? "bg-steel font-medium text-white shadow-sm" : "hover:bg-steel-wash"}`;

/** Dãy nút chọn một trong vài cách xem. */
export function Segments<T extends string>({ label, options, value, onChange }: { label: string; options: readonly { value: T; label: string }[]; value: T; onChange: (value: T) => void }) {
  return (
    <div className={`${segmentsClass} mb-4`} role="group" aria-label={label}>
      {options.map((o) => (
        <button key={o.value} type="button" aria-pressed={value === o.value} onClick={() => onChange(o.value)} className={segmentClass(value === o.value)}>
          {o.label}
        </button>
      ))}
    </div>
  );
}
