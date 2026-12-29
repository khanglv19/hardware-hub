import type { PriceTier } from "./types";

const number = new Intl.NumberFormat("vi-VN", { maximumFractionDigits: 3 });
const today = new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Ho_Chi_Minh" });

export const money = (value: number) => number.format(value) + "đ";
export const quantity = (value: number) => number.format(value);
export const percent = (value: number) => (value * 100).toLocaleString("vi-VN", { maximumFractionDigits: 1 }) + "%";

/** Rút gọn cho trục biểu đồ: 1,2 tỷ, 350 tr, 800 k. */
export function shortMoney(value: number): string {
  const short = (n: number) => n.toLocaleString("vi-VN", { maximumFractionDigits: 1 });
  const size = Math.abs(value);
  if (size >= 1e9) return short(value / 1e9) + " tỷ";
  if (size >= 1e6) return short(value / 1e6) + " tr";
  if (size >= 1e3) return short(value / 1e3) + " k";
  return short(value);
}

// Máy chủ gửi giờ cửa hàng không kèm múi giờ, nên cắt chuỗi thay vì đổi qua giờ của máy đang xem.
export const date = (iso: string) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}/${iso.slice(0, 4)}`;
export const time = (iso: string) => iso.slice(11, 16);
export const dateTime = (iso: string) => `${time(iso)} ${date(iso)}`;

/** Ngày hôm nay ở cửa hàng (giờ Việt Nam), dạng yyyy-MM-dd. */
export const todayIso = () => today.format(new Date());

export function addDays(iso: string, days: number): string {
  const value = new Date(iso + "T00:00:00Z");
  value.setUTCDate(value.getUTCDate() + days);
  return value.toISOString().slice(0, 10);
}

export const monthStart = (iso: string) => iso.slice(0, 8) + "01";

/** Thuộc tính cho ô nhập số lẻ: gõ sai kiểu thì trình duyệt báo ngay, thay vì số bị hiểu thành trống hoặc 0. */
export const decimalInput = { inputMode: "decimal", pattern: "\\s*-?\\d+([.,]\\d+)?\\s*", title: "Gõ số, không tách hàng nghìn. Phần lẻ gõ dấu phẩy, ví dụ 1234,5" } as const;

/** Đọc số người Việt hay gõ: "7,21" hoặc "7.21" là số lẻ. Không phải số thì trả null. */
export function parseDecimal(text: string): number | null {
  const value = Number(text.trim().replace(",", "."));
  return text.trim() === "" || Number.isNaN(value) ? null : value;
}

export const TIERS: { value: PriceTier; label: string }[] = [
  { value: "Retail", label: "Lẻ" },
  { value: "Worker", label: "Thợ" },
  { value: "Contractor", label: "Nhà thầu" },
  { value: "Dealer", label: "Đại lý" },
];

export const tierName = (tier: PriceTier) => TIERS.find((t) => t.value === tier)?.label ?? tier;

const methods: Record<string, string> = {
  Cash: "Tiền mặt",
  BankTransfer: "Chuyển khoản",
  MoMo: "MoMo",
  ZaloPay: "ZaloPay",
  DebtCredit: "Trừ công nợ",
};

export const methodName = (method: string) => methods[method] ?? method;
