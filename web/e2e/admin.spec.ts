import { type APIRequestContext, expect, type Page, test } from "@playwright/test";

const OWNER = { username: "chu", password: "matkhau123" };
let counter: APIRequestContext;
let product: { id: string; units: { id: string }[] };

/** Bán tại quầy bằng đúng các lệnh app tính tiền gọi. */
async function sell(quantity: number): Promise<string> {
  const added = await counter.post("/api/v1/cart/items", { data: { productId: product.id, productUnitId: product.units[0].id, quantity } });
  expect(added.ok(), await added.text()).toBe(true);
  const { total } = await added.json();
  const paid = await counter.post("/api/v1/cart/checkout", {
    headers: { "Idempotency-Key": crypto.randomUUID() },
    data: { expectedTotal: total, payments: [{ method: "Cash", amount: total }] },
  });
  expect(paid.ok(), await paid.text()).toBe(true);
  return (await paid.json()).number;
}

async function signIn(page: Page) {
  await page.goto("/");
  await expect(page).toHaveURL(/\/login\//);
  await page.getByLabel("Tên đăng nhập").fill(OWNER.username);
  await page.getByLabel("Mật khẩu").fill(OWNER.password);
  await page.getByRole("button", { name: "Đăng nhập" }).click();
  await expect(page.getByRole("heading", { name: "Tổng quan" })).toBeVisible();
}

const open = (page: Page, name: string) => page.getByRole("navigation").getByRole("link", { name, exact: true }).click();

test.beforeAll(async ({ playwright }) => {
  const setup = await playwright.request.newContext();
  const { required } = await (await setup.get("/api/v1/setup")).json();
  if (!required) throw new Error("Cơ sở dữ liệu này đã có người dùng. Chỉ chạy kịch bản trên cơ sở dữ liệu thử còn trống.");
  expect((await setup.post("/api/v1/setup", { data: { ...OWNER, displayName: "Dì Hoa" } })).ok()).toBe(true);
  const { token } = await (await setup.post("/api/v1/session", { data: OWNER })).json();
  counter = await playwright.request.newContext({ extraHTTPHeaders: { Authorization: `Bearer ${token}` } });
  const created = await counter.post("/api/v1/products", {
    data: { code: "LED9", name: "Bóng đèn LED 9W", baseUnit: "cái", units: [], barcodes: [], prices: [{ unitName: "cái", tier: "Retail", price: 45_000 }] },
  });
  expect(created.ok(), await created.text()).toBe(true);
  product = await created.json();
  expect((await counter.put("/api/v1/shifts/current")).ok()).toBe(true);
});

// Các kịch bản dùng chung dữ liệu tạo ở trên nên chạy lần lượt, một cái hỏng thì dừng
test.describe.configure({ mode: "serial" });

// Trang vẫn chạy khi thiếu tệp tải trước, nên phải bắt riêng lỗi 404
let missing: string[] = [];
test.beforeEach(async ({ page }) => {
  missing = [];
  page.on("response", (r) => r.status() === 404 && missing.push(r.url()));
  await signIn(page);
});
test.afterEach(() => expect(missing).toEqual([]));

test("thêm hàng, đặt giá, đổi giá hàng loạt", async ({ page }) => {
  await open(page, "Hàng và giá bán");
  await page.getByRole("link", { name: "Thêm mặt hàng" }).click();
  await page.getByLabel("Tên hàng").fill("Ống PVC 21 Bình Minh");
  await page.getByLabel("Mã hàng").fill("ONG21");
  await page.getByLabel("Đơn vị gốc").fill("cây");
  await page.getByRole("button", { name: "Thêm đơn vị quy đổi" }).click();
  await page.getByLabel("Tên đơn vị").fill("bó");
  await page.getByLabel("Một bó bằng bao nhiêu cây").fill("10");
  await page.getByRole("button", { name: "Thêm mặt hàng" }).click();
  await expect(page.getByText("Đã thêm mặt hàng.")).toBeVisible();

  await page.getByRole("group", { name: "Mỗi cây" }).getByLabel("Lẻ").fill("32000");
  await page.getByRole("button", { name: "Lưu 1 mức giá" }).click();
  await expect(page.getByText("Đã lưu giá bán.")).toBeVisible();
  await expect(page.getByRole("region", { name: "Lịch sử giá" })).toContainText("32.000đ/cây");

  await open(page, "Đổi giá hàng loạt");
  await page.getByLabel("Tên hàng có chữ").fill("ong 21");
  await page.getByLabel("Tăng bao nhiêu %").fill("10");
  await page.getByRole("button", { name: "Xem trước giá mới" }).click();
  await expect(page.getByRole("region", { name: "Xem trước giá mới" })).toContainText("35.200đ");
  await page.getByLabel("Lý do đổi giá").fill("Nhà máy tăng giá");
  await page.getByRole("button", { name: "Áp dụng 1 mức giá" }).click();
  await expect(page.getByText("Đã đổi 1 mức giá.")).toBeVisible();
  await open(page, "Hàng và giá bán");
  await expect(page.getByRole("row", { name: /Ống PVC 21/ })).toContainText("35.200đ/cây");
});

test("hủy hóa đơn phải chọn nguồn tiền hoàn, báo cáo và nhật ký cập nhật theo", async ({ page }) => {
  const kept = await sell(1);
  const cancelled = await sell(2);
  await open(page, "Hóa đơn");
  await page.getByRole("button", { name: cancelled }).click();
  const sheet = page.getByRole("dialog");

  const download = page.waitForEvent("download");
  await sheet.getByRole("button", { name: "Tải PDF để in" }).click();
  expect((await download).suggestedFilename()).toBe(`hoa-don-${cancelled}.pdf`);
  await expect(sheet.getByRole("button", { name: "Tải PDF để in lại" })).toBeVisible();

  await sheet.getByRole("button", { name: "Hủy hóa đơn" }).click();
  await sheet.getByLabel("Lý do hủy").fill("Bán nhầm hàng");
  await sheet.getByRole("button", { name: "Hủy hóa đơn" }).click();
  await expect(sheet.getByText("Dì Hoa đã hủy lúc")).toBeHidden(); // chưa chọn nguồn tiền thì form không gửi
  await sheet.getByLabel(/Két ca của Dì Hoa/).check();
  await sheet.getByRole("button", { name: "Hủy hóa đơn" }).click();
  await expect(sheet.getByText("Dì Hoa đã hủy lúc")).toBeVisible();
  await expect(sheet.getByText("lấy từ két của ca")).toBeVisible();
  await sheet.getByRole("button", { name: "Đóng" }).click();
  await expect(page.getByRole("row", { name: new RegExp(cancelled) })).toContainText("Đã hủy");
  await expect(page.getByRole("row", { name: new RegExp(kept) })).not.toContainText("Đã hủy");

  await open(page, "Doanh thu và lãi");
  await expect(page.getByRole("region", { name: "Doanh thu theo ngày" })).toContainText("45.000đ");
  await open(page, "Nhật ký tại quầy");
  await expect(page.getByRole("region", { name: "Nhật ký tại quầy" })).toContainText("Bóng đèn LED 9W");
  await open(page, "Các ca bán hàng");
  await expect(page.getByRole("region", { name: "Các ca bán hàng" })).toContainText("Dì Hoa");
});

test("khuyến mãi đặt trên web thì quầy bán đúng giá giảm", async ({ page }) => {
  await open(page, "Khuyến mãi");
  await page.getByRole("button", { name: "Thêm chương trình" }).click();
  const sheet = page.getByRole("dialog");
  await sheet.getByLabel("Tên chương trình").fill("Tuần lễ đèn LED");
  await sheet.getByLabel("Giảm bao nhiêu %").fill("20");
  await sheet.getByLabel("Tìm hàng để thêm").fill("den led");
  await sheet.getByRole("button", { name: /Bóng đèn LED 9W/ }).click();
  await sheet.getByRole("button", { name: "Lưu chương trình" }).click();
  await expect(page.getByRole("row", { name: /Tuần lễ đèn LED/ })).toContainText("Đang chạy");
  const scan = await (await counter.get("/api/v1/products/scan?code=LED9")).json();
  expect(scan.prices[product.units[0].id].price).toBe(36_000);
});

test("khách quầy thêm nhanh được đặt hạn mức nợ, sửa dở thì hỏi trước khi đóng", async ({ page }) => {
  expect((await counter.post("/api/v1/customers/quick", { data: { name: "Anh Tư", phone: "0909123456" } })).ok()).toBe(true);
  await open(page, "Khách hàng");
  await expect(page.getByRole("row", { name: /Anh Tư/ })).toContainText("Không cho nợ");
  await page.getByRole("button", { name: "Anh Tư" }).click();
  const sheet = page.getByRole("dialog");
  await sheet.getByLabel("Hạn mức nợ").fill("5000000");
  page.once("dialog", (d) => d.dismiss());
  await sheet.getByRole("button", { name: "Đóng" }).click();
  await expect(sheet.getByLabel("Hạn mức nợ")).toHaveValue("5.000.000");
  await sheet.getByRole("button", { name: "Lưu khách" }).click();
  await expect(page.getByRole("row", { name: /Anh Tư/ })).toContainText("5.000.000đ");

  await open(page, "Nhà cung cấp");
  await page.getByRole("button", { name: "Thêm nhà cung cấp" }).click();
  await page.getByRole("dialog").getByLabel("Tên nhà cung cấp").fill("Nhựa Bình Minh");
  await page.getByRole("dialog").getByRole("button", { name: "Lưu nhà cung cấp" }).click();
  await expect(page.getByRole("row", { name: /Nhựa Bình Minh/ })).toBeVisible();
});

test("đăng xuất rồi thì phải đăng nhập lại", async ({ page }) => {
  await page.getByRole("button", { name: "Đăng xuất" }).click();
  await expect(page).toHaveURL(/\/login\//);
  await page.goto("/invoices/");
  await expect(page).toHaveURL(/\/login\/\?next=/);
});
