import { expect, test } from "@playwright/test";
import { type ChildProcess, spawn } from "node:child_process";
import { createServer, request as forward, type Server } from "node:http";
import { resolve } from "node:path";

// Vào web từ xa qua cổng Cloudflare chạy thử trên máy này (xem cloud/test/run-local.mts).
// API phải mở trên CSDL thử với ReportCopy__Url=http://127.0.0.1:8788 và ReportCopy__Key=khoa-gui-bao-cao-thu.
const SHOP = new URL(process.env.HARDWAREHUB_URL ?? "http://127.0.0.1:5180");
const LINE_PORT = 8786;
const REMOTE = "http://127.0.0.1:8787";

let cloud: ChildProcess;
let line: Server;

/** Đường mạng của cửa hàng: đóng lại là coi như máy tắt hoặc rớt mạng. */
const connect = () =>
  new Promise<void>((done) => {
    line = createServer((request, response) => {
      const onward = forward(new URL(request.url!, SHOP), { method: request.method, headers: { ...request.headers, host: SHOP.host } }, (answer) => {
        response.writeHead(answer.statusCode!, answer.headers);
        answer.pipe(response);
      });
      onward.on("error", () => response.destroy());
      request.pipe(onward);
    }).listen(LINE_PORT, "127.0.0.1", done);
  });
const disconnect = () => new Promise((done) => (line.close(done), line.closeAllConnections()));

test.describe.configure({ mode: "serial" });

test.beforeAll(async () => {
  test.setTimeout(60_000);
  await connect();
  cloud = spawn(process.execPath, ["test/run-local.mts"], { cwd: resolve(__dirname, "../../cloud"), env: { ...process.env, HARDWAREHUB_URL: `http://127.0.0.1:${LINE_PORT}` }, stdio: ["ignore", "ignore", "inherit"] });
  await expect.poll(() => fetch(REMOTE).then((r) => r.status, () => 0), { timeout: 45_000 }).toBe(200);
});

test.afterAll(async () => {
  await Promise.all([new Promise((done) => (cloud.once("exit", done), cloud.kill())), disconnect()]);
});

test("từ xa dùng được web khi máy cửa hàng bật, xem bản sao khi máy tắt", async ({ page, request }) => {
  const headers = { "X-HardwareHub-Web": "1" };
  // Tài khoản chủ chỉ tạo được tại cửa hàng
  const owner = { username: "chu", displayName: "Dì Hoa", password: "matkhau123" };
  expect((await request.post(`${REMOTE}/api/v1/setup`, { data: owner })).status()).toBe(403);
  expect((await request.post(new URL("/api/v1/setup", SHOP).href, { data: owner })).ok()).toBeTruthy();

  await page.goto(REMOTE);
  await page.getByLabel("Tên đăng nhập").fill("chu");
  await page.getByLabel("Mật khẩu").fill("matkhau123");
  await page.getByRole("button", { name: "Đăng nhập" }).click();
  await expect(page.getByRole("heading", { name: "Tổng quan" })).toBeVisible();
  const cookie = (await page.context().cookies()).find((c) => c.name === "hh_session");
  expect(cookie).toMatchObject({ httpOnly: true, secure: true, sameSite: "Strict" });

  // Sửa dữ liệu từ xa được, bán hàng từ xa thì không
  const added = await page.request.post(`${REMOTE}/api/v1/products`, { headers, data: { code: "ONG27", name: "Ống nhựa Đệ Nhất 27", baseUnit: "cây", units: [], prices: [], barcodes: [], minStock: 5 } });
  expect(added.ok(), await added.text()).toBeTruthy();
  expect((await page.request.get(`${REMOTE}/api/v1/cart`)).status()).toBe(403);

  await page.goto(`${REMOTE}/backups/`);
  await page.getByRole("button", { name: "Gửi ngay" }).click();
  await expect
    .poll(async () => {
      const stock = await page.request.get(`${REMOTE}/api/copy/stock`);
      return stock.ok() ? await stock.text() : "";
    }, { timeout: 20_000 })
    .toContain("Ống nhựa Đệ Nhất 27");

  await disconnect();
  await page.goto(REMOTE);
  await expect(page.getByText("Máy cửa hàng đang tắt hoặc mất mạng.")).toBeVisible();
  await page.getByRole("link", { name: "Xem bản sao báo cáo" }).click();
  await expect(page.getByRole("heading", { name: /Bản sao báo cáo/ })).toBeVisible();
  await expect(page.getByText(/Số liệu đến \d\d:\d\d ngày/)).toBeVisible();
  await page.getByRole("button", { name: "Tồn kho" }).click();
  await page.getByLabel("Tìm theo mã hoặc tên hàng").fill("ong nhua de nhat");
  await expect(page.getByRole("region", { name: "Tồn kho" }).getByRole("row")).toHaveCount(2);
  for (const [tab, heading] of [["Doanh thu", "Bán chạy nhất trong tháng"], ["Công nợ", "Khách nợ cửa hàng"], ["Kết toán", "90 ngày gần nhất"]]) {
    await page.getByRole("button", { name: tab, exact: true }).click();
    await expect(page.getByRole("heading", { name: heading })).toBeVisible();
  }

  await connect();
  await page.getByRole("link", { name: "Vào bản đầy đủ" }).click();
  await expect(page.getByRole("heading", { name: "Tổng quan" })).toBeVisible();
});
