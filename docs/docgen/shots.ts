/**
 * Chụp màn hình web cho tài liệu, lưu ở img/web-*.jpg. Cần API đang mở trên một CSDL thử có dữ liệu (HARDWAREHUB_URL,
 * HARDWAREHUB_USER, HARDWAREHUB_PASSWORD) và cổng từ xa chạy thử (`npm run local` trong thư mục cloud) đã nhận bản sao báo cáo.
 * Chỉ mở và gõ thử, không bấm lưu. Hình app (img/app-*.jpg) chụp tay trên Windows.
 */
import { chromium, type Page } from "playwright";

const WEB = process.env.HARDWAREHUB_URL ?? "http://127.0.0.1:5181";
const REMOTE = process.env.HARDWAREHUB_REMOTE_URL ?? "http://127.0.0.1:8787";

const shoot = async (page: Page, name: string) => {
  await page.waitForLoadState("networkidle");
  await page.waitForTimeout(300);
  await page.screenshot({ path: `${import.meta.dirname}/img/web-${name}.jpg`, type: "jpeg", quality: 82 });
};

const browser = await chromium.launch();
const quick = 8_000;
const desktop = await (await browser.newContext({ viewport: { width: 1280, height: 760 }, deviceScaleFactor: 1.5 })).newPage();
desktop.setDefaultTimeout(quick);
const phone = await (await browser.newContext({ viewport: { width: 390, height: 800 }, deviceScaleFactor: 2 })).newPage();

await desktop.goto(`${WEB}/login/`);
await desktop.getByLabel("Tên đăng nhập").fill(process.env.HARDWAREHUB_USER ?? "");
await desktop.getByLabel("Mật khẩu").fill(process.env.HARDWAREHUB_PASSWORD ?? "");
await desktop.getByRole("button", { name: "Đăng nhập" }).click();
await desktop.getByRole("heading", { name: "Tổng quan" }).waitFor();

const firstRow = (page: Page) => page.locator("tbody tr").first().getByRole("button").first();
const pages: Record<string, { path: string; open?: (page: Page) => Promise<unknown> }> = {
  overview: { path: "/" },
  sales: { path: "/sales/" },
  invoice: { path: "/invoices/", open: async (page) => { await page.getByRole("button", { name: "30 ngày" }).click(); await firstRow(page).click(); } },
  products: { path: "/products/" },
  product: { path: "/products/", open: (page) => page.locator("tbody tr").nth(4).getByRole("link").first().click().then(() => page.getByLabel("Tên hàng").waitFor()) },
  purchase: { path: "/purchases/new/" },
  shifts: { path: "/shifts/" },
  "shift-expenses": { path: "/shifts/", open: (page) => page.locator("tbody").getByRole("button", { name: /^\d[\d.]*đ$/ }).first().click() },
  "counter-actions": { path: "/counter-actions/", open: (page) => page.getByRole("button", { name: "30 ngày" }).click() },
  user: { path: "/users/", open: (page) => page.locator("tbody tr").nth(1).getByRole("button").first().click() },
  settings: { path: "/settings/" },
};
for (const [name, { path, open }] of Object.entries(pages)) {
  await desktop.goto(WEB + path);
  await desktop.waitForLoadState("networkidle");
  await open?.(desktop);
  await shoot(desktop, name);
}

await phone.goto(`${REMOTE}/copy/`);
for (const [name, tab] of Object.entries({ "copy-overview": "Tổng quan", "copy-sales": "Doanh thu", "copy-stock": "Tồn kho" })) {
  await phone.getByRole("button", { name: tab, exact: true }).click();
  await shoot(phone, name);
}
await browser.close();
