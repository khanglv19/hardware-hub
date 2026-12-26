/**
 * Chụp màn hình web và sơ đồ cho tài liệu. Cần API đang mở trên một CSDL thử có dữ liệu (HARDWAREHUB_URL, HARDWAREHUB_USER,
 * HARDWAREHUB_PASSWORD) và cổng từ xa chạy thử (`npm run local` trong thư mục cloud) đã nhận bản sao báo cáo.
 */
import { chromium } from "playwright";

const WEB = process.env.HARDWAREHUB_URL ?? "http://127.0.0.1:5181";
const REMOTE = process.env.HARDWAREHUB_REMOTE_URL ?? "http://127.0.0.1:8787";
const file = (name: string) => `${import.meta.dirname}/img/${name}.png`;

const browser = await chromium.launch();
const desktop = await (await browser.newContext({ viewport: { width: 1366, height: 768 }, deviceScaleFactor: 1.5 })).newPage();
const phone = await (await browser.newContext({ viewport: { width: 390, height: 800 }, deviceScaleFactor: 2 })).newPage();

await desktop.goto(`${WEB}/login/`);
await desktop.getByLabel("Tên đăng nhập").fill(process.env.HARDWAREHUB_USER ?? "");
await desktop.getByLabel("Mật khẩu").fill(process.env.HARDWAREHUB_PASSWORD ?? "");
await desktop.getByRole("button", { name: "Đăng nhập" }).click();
await desktop.getByRole("heading", { name: "Tổng quan" }).waitFor();

const pages = { overview: "/", products: "/products/", shifts: "/shifts/", "counter-actions": "/counter-actions/" };
for (const [name, path] of Object.entries(pages)) {
  await desktop.goto(WEB + path);
  await desktop.waitForLoadState("networkidle");
  await desktop.screenshot({ path: file(name) });
}

await phone.goto(`${REMOTE}/copy/`);
for (const [name, tab] of Object.entries({ "copy-overview": "Tổng quan", "copy-sales": "Doanh thu", "copy-stock": "Tồn kho" })) {
  await phone.getByRole("button", { name: tab, exact: true }).click();
  await phone.waitForTimeout(500);
  await phone.screenshot({ path: file(name) });
}

await desktop.goto(`file://${import.meta.dirname}/diagrams.html`);
for (const id of ["architecture", "remote", "sale"]) await desktop.locator(`#${id}`).screenshot({ path: file(`diagram-${id}`) });
await browser.close();
