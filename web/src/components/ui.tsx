"use client";

import { ArrowLeft, CircleAlert, CircleCheck, Search, X } from "lucide-react";
import Link from "next/link";
import { useEffect, useId, useRef } from "react";
import { errorMessage } from "@/lib/api";
import { confirmLeave, useUnsavedWarning } from "@/lib/unsaved";

const buttonStyles = {
  primary: "bg-steel text-white shadow-sm shadow-steel-deep/30 hover:bg-steel-deep",
  secondary: "glass-control border border-edge/50 text-ink hover:bg-white",
  danger: "bg-oxide text-white shadow-sm hover:bg-[#7d2413]",
  quiet: "text-steel hover:bg-steel-wash",
};

export const buttonClass = (kind: keyof typeof buttonStyles = "primary") =>
  `inline-flex min-h-10 items-center justify-center gap-2 rounded-xl px-4 py-2 text-sm font-medium whitespace-nowrap disabled:cursor-not-allowed disabled:opacity-50 ${buttonStyles[kind]}`;

export function Button({ kind = "primary", className = "", type = "button", ...props }: React.ComponentProps<"button"> & { kind?: keyof typeof buttonStyles }) {
  return <button type={type} className={`${buttonClass(kind)} ${className}`} {...props} />;
}

export const inputClass =
  "glass-control min-h-10 w-full rounded-xl border border-edge px-3 py-2 text-base sm:text-sm placeholder:text-muted hover:border-steel disabled:border-edge/40 disabled:bg-white/35 disabled:text-muted aria-invalid:border-oxide";

export function Field({ label, hint, className = "", children }: { label: string; hint?: string; className?: string; children: (id: string) => React.ReactNode }) {
  const id = useId();
  return (
    <div className={className}>
      <label htmlFor={id} className="mb-1 block text-sm font-medium">
        {label}
      </label>
      {children(id)}
      {hint && <p className="mt-1 text-sm text-muted">{hint}</p>}
    </div>
  );
}

type TextFieldProps = Omit<React.ComponentProps<"input">, "onChange" | "value"> & { label: string; hint?: string; value: string; onChange: (value: string) => void };

export function TextField({ label, hint, value, onChange, className, ...props }: TextFieldProps) {
  return (
    <Field label={label} hint={hint} className={className}>
      {(id) => <input id={id} className={inputClass} value={value} onChange={(e) => onChange(e.target.value)} {...props} />}
    </Field>
  );
}

/** Số tiền: gõ tới đâu tách hàng nghìn tới đó. `null` là để trống. */
export function MoneyInput({ value, onChange, allowNegative, ...props }: Omit<React.ComponentProps<"input">, "value" | "onChange"> & { value: number | null; onChange: (value: number | null) => void; allowNegative?: boolean }) {
  return (
    <input
      inputMode={allowNegative ? "text" : "numeric"}
      className={`${inputClass} text-right tabular-nums`}
      value={value === null ? "" : Object.is(value, -0) ? "-" : value.toLocaleString("vi-VN")}
      onChange={(e) => {
        const digits = e.target.value.replace(/\D/g, "").slice(0, 13);
        const negative = allowNegative && e.target.value.trim().startsWith("-");
        onChange(digits === "" ? (negative ? -0 : null) : Number(digits) * (negative ? -1 : 1));
      }}
      {...props}
    />
  );
}

export function MoneyField({ label, hint, className, ...props }: React.ComponentProps<typeof MoneyInput> & { label: string; hint?: string }) {
  return (
    <Field label={label} hint={hint} className={className}>
      {(id) => <MoneyInput id={id} {...props} />}
    </Field>
  );
}

export function SelectField({ label, hint, className, options, value, onChange, ...props }: Omit<React.ComponentProps<"select">, "onChange"> & { label: string; hint?: string; options: { value: string; label: string }[]; onChange: (value: string) => void }) {
  return (
    <Field label={label} hint={hint} className={className}>
      {(id) => (
        <select id={id} className={inputClass} value={value} onChange={(e) => onChange(e.target.value)} {...props}>
          {options.map((o) => (
            <option key={o.value} value={o.value}>
              {o.label}
            </option>
          ))}
        </select>
      )}
    </Field>
  );
}

/** `boxed`: đứng cạnh ô tìm kiếm, ngoài tấm kính, nên tự có nền để đọc được. */
export function Checkbox({ label, checked, onChange, disabled, boxed }: { label: string; checked: boolean; onChange: (checked: boolean) => void; disabled?: boolean; boxed?: boolean }) {
  return (
    <label className={`flex min-h-10 items-center gap-2 text-sm ${boxed ? "glass-control rounded-xl border border-edge/50 px-3" : ""}`}>
      <input type="checkbox" className="size-4 accent-steel" checked={checked} disabled={disabled} onChange={(e) => onChange(e.target.checked)} />
      {label}
    </label>
  );
}

export function SearchBox({ value, onChange, label }: { value: string; onChange: (value: string) => void; label: string }) {
  return (
    <div className="relative min-w-56 flex-1">
      <Search aria-hidden className="pointer-events-none absolute top-1/2 left-3 z-10 size-4 -translate-y-1/2 text-muted" />
      <input type="search" aria-label={label} placeholder={label} className={`${inputClass} pl-9`} value={value} onChange={(e) => onChange(e.target.value)} />
    </div>
  );
}

export function ErrorNote({ error }: { error: unknown }) {
  if (!error) return null;
  return (
    <p role="alert" className="flex items-start gap-2 rounded-xl bg-oxide-wash px-3 py-2 text-sm text-oxide">
      <CircleAlert aria-hidden className="mt-0.5 size-4 shrink-0" />
      {typeof error === "string" ? error : errorMessage(error)}
    </p>
  );
}

export function SuccessNote({ children }: { children: React.ReactNode }) {
  if (!children) return null;
  return (
    <p role="status" className="flex items-start gap-2 rounded-xl bg-good-wash px-3 py-2 text-sm text-good">
      <CircleCheck aria-hidden className="mt-0.5 size-4 shrink-0" />
      {children}
    </p>
  );
}

/** Chứng từ lưu rồi không sửa được, nên gõ Enter trong ô nhập không được gửi form. */
export function keepEnter(event: React.KeyboardEvent) {
  if (event.key === "Enter" && event.target instanceof HTMLInputElement) event.preventDefault();
}

const badgeStyles = {
  neutral: "bg-steel-deep/8 text-muted",
  good: "bg-good-wash text-good",
  warning: "bg-tape-wash text-[#6b4e00]",
  danger: "bg-oxide-wash text-oxide",
};

export function Badge({ kind = "neutral", children }: { kind?: keyof typeof badgeStyles; children: React.ReactNode }) {
  return <span className={`inline-block rounded-md px-1.5 py-0.5 text-xs font-medium whitespace-nowrap ${badgeStyles[kind]}`}>{children}</span>;
}

export function PageHeader({ title, description, children }: { title: string; description?: string; children?: React.ReactNode }) {
  return (
    <header className="mb-5 flex flex-wrap items-end justify-between gap-x-6 gap-y-3">
      <div>
        <h1 className="narrow text-3xl font-semibold">{title}</h1>
        {description && <p className="mt-1 max-w-2xl text-sm text-pretty text-[#2f424c]">{description}</p>}
      </div>
      {children && <div className="flex flex-wrap gap-2">{children}</div>}
    </header>
  );
}

export function Panel({ title, action, className = "", children }: { title?: string; action?: React.ReactNode; className?: string; children: React.ReactNode }) {
  return (
    <section className={`glass rounded-2xl p-4 sm:p-5 ${className}`}>
      {(title || action) && (
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          {title && <h2 className="narrow text-lg font-semibold">{title}</h2>}
          {action}
        </div>
      )}
      {children}
    </section>
  );
}

/** Khung trượt từ bên phải để xem và sửa một mục mà vẫn giữ danh sách phía sau. */
export function Sheet({ title, dirty = false, onClose, children }: { title: string; dirty?: boolean; onClose: () => void; children: React.ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null);
  const headingId = useId();
  useUnsavedWarning(dirty);
  useEffect(() => {
    const dialog = ref.current;
    dialog?.showModal();
    return () => dialog?.close();
  }, []);

  const close = () => {
    if (!dirty || window.confirm("Phần vừa nhập chưa được lưu. Vẫn đóng?")) onClose();
  };
  return (
    <dialog
      ref={ref}
      aria-labelledby={headingId}
      className="sheet rounded-2xl border border-white/80 text-ink shadow-2xl"
      onCancel={(e) => {
        e.preventDefault();
        close();
      }}
      onMouseDown={(e) => {
        if (e.target === ref.current) close();
      }}
    >
      <div className="flex min-h-full flex-col">
        <div className="sticky top-0 z-10 flex items-center justify-between gap-4 glass-edge border-b border-line px-5 py-3">
          <h2 id={headingId} className="narrow text-xl font-semibold">
            {title}
          </h2>
          <button type="button" onClick={close} aria-label="Đóng" className="grid size-10 place-items-center rounded-xl text-muted hover:bg-steel-wash">
            <X aria-hidden className="size-5" />
          </button>
        </div>
        <div className="flex-1 px-5 py-4">{children}</div>
      </div>
    </dialog>
  );
}

/** Nút lưu của biểu mẫu dài: luôn nằm trong tầm mắt ở mép dưới, kèm lỗi hoặc lời báo của lần lưu. */
export function ActionBar({ children, notes }: { children: React.ReactNode; notes?: React.ReactNode }) {
  return (
    <div className="action-bar glass-edge sticky z-10 space-y-2 border-line px-4 py-3 sm:px-5">
      {notes}
      <div className="flex flex-wrap items-center gap-x-4 gap-y-2 text-sm">{children}</div>
    </div>
  );
}

/** Một dòng "nhãn: giá trị" trong <dl> của khung chi tiết. */
export function DetailRow({ label, children, strong }: { label: string; children: React.ReactNode; strong?: boolean }) {
  return (
    <div className={`flex justify-between gap-4 py-1 ${strong ? "text-base font-semibold" : ""}`}>
      <dt className={strong ? "" : "text-muted"}>{label}</dt>
      <dd className="text-right tabular-nums">{children}</dd>
    </div>
  );
}

export function BackLink({ href, children }: { href: string; children: React.ReactNode }) {
  return (
    <Link href={href} onClick={(e) => !confirmLeave() && e.preventDefault()} className="mb-3 inline-flex items-center gap-1 text-sm text-steel underline-offset-4 hover:underline">
      <ArrowLeft aria-hidden className="size-4" />
      {children}
    </Link>
  );
}
