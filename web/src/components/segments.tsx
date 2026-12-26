/** Dãy nút chọn một trong vài cách xem. */
export function Segments<T extends string>({ label, options, value, onChange }: { label: string; options: readonly { value: T; label: string }[]; value: T; onChange: (value: T) => void }) {
  return (
    <div className="mb-4 inline-flex max-w-full flex-wrap rounded border border-line bg-white p-0.5" role="group" aria-label={label}>
      {options.map((o) => (
        <button key={o.value} type="button" aria-pressed={value === o.value} onClick={() => onChange(o.value)} className={`min-h-9 rounded-sm px-3 text-sm ${value === o.value ? "bg-steel font-medium text-white" : "hover:bg-steel-wash"}`}>
          {o.label}
        </button>
      ))}
    </div>
  );
}
