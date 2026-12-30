import { readFileSync } from "node:fs";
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

/** Menu gập theo nhóm: trang nằm trong nhóm đang đóng thì mở nhóm đó trước. */
async function open(page: Page, name: string) {
  const menu = page.getByRole("navigation");
  const link = page.getByRole("link", { name, exact: true, includeHidden: true });
  const group = menu.locator("div", { has: link }).getByRole("button", { expanded: false });
  if ((await group.count()) > 0) await group.click();
  await menu.getByRole("link", { name, exact: true }).click();
}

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
  const spend = async (amount: number, note: string) => {
    const saved = await counter.post("/api/v1/shifts/current/expenses", { data: { amount, note }, headers: { "Idempotency-Key": `e2e-expense-${amount}` } });
    expect(saved.ok(), await saved.text()).toBe(true);
    return (await saved.json()).number as string;
  };
  await spend(30_000, "Ăn uống");
  const typo = await spend(500_000, "Tiền xăng");
  expect((await counter.post(`/api/v1/shifts/current/expenses/${typo}/cancel`, { data: { reason: "Gõ dư số 0" }, headers: { "Idempotency-Key": "e2e-huy" } })).ok()).toBe(true);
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
  await page.getByLabel("Mã hàng").fill("ong21");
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
  await sheet.getByLabel(/két ca của Dì Hoa/).check();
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
  await page.getByRole("button", { name: "Xem chi vặt của ca, tổng 30.000đ" }).click();
  await expect(sheet.getByRole("row", { name: /Ăn uống/ })).toContainText("30.000đ");
  await expect(sheet.getByRole("row", { name: /Tiền xăng/ })).toContainText("Đã hủy: Gõ dư số 0");
  await sheet.getByRole("button", { name: "Đóng" }).click();
});

test("menu mở từng nhóm, ngày gõ kiểu ngày/tháng/năm, bấm cả dòng để xem", async ({ page }) => {
  const menu = page.getByRole("navigation");
  const [sales, stock] = ["Bán ra", "Hàng và kho"].map((name) => menu.getByRole("button", { name }));
  await sales.click();
  await stock.click();
  await expect(stock).toHaveAttribute("aria-expanded", "true");
  await expect(sales).toHaveAttribute("aria-expanded", "false");

  await open(page, "Hóa đơn");
  await expect(sales).toHaveAttribute("aria-expanded", "true");
  const from = page.getByLabel("Từ ngày");
  await from.fill("31/02/2026");
  await expect(from).toHaveAttribute("aria-invalid", "true"); // không có ngày này
  await from.fill("1/2/2026");
  await from.press("Enter");
  await expect(from).toHaveValue("01/02/2026");

  const row = page.getByRole("row", { name: /Đã hủy/ });
  await row.getByText("Đã hủy").click();
  await expect(page.getByRole("dialog")).toContainText("Dì Hoa đã hủy lúc");
});

test("menu trái cách đều ba mép cả khi trang ngắn, nhóm dài nhất mở ra vẫn không phải cuộn", async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 640 }); // màn hình 1920×1080 đặt cỡ chữ 150%
  await open(page, "Kiểm kho");
  const menu = page.getByRole("navigation");
  const box = await page.getByRole("banner").boundingBox();
  expect(box).toMatchObject({ x: 12, y: 12, height: 640 - 24 });
  expect(await menu.evaluate((el) => el.scrollHeight - el.clientHeight)).toBe(0);
  await page.setViewportSize({ width: 1240, height: 640 }); // thu cửa sổ lại một chút thì tiêu đề bảng vẫn ghim
  await open(page, "Hàng và giá bán");
  await expect(page.getByRole("columnheader", { name: "Tên hàng" })).toHaveCSS("position", "sticky");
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

test("nhập hàng, trả hàng và trả nợ nhà cung cấp, chọn tiền có qua két hay không", async ({ page }) => {
  await open(page, "Nhập hàng");
  await page.getByRole("link", { name: "Lập phiếu nhập" }).click();
  await expect(page.getByRole("heading", { name: "Lập phiếu nhập" })).toBeVisible();
  await page.getByLabel("Nhà cung cấp", { exact: true }).selectOption({ label: "Nhựa Bình Minh" });
  // Quét mã hoặc gõ đúng mã rồi Enter là thêm dòng, không gửi phiếu
  await page.getByLabel("Tìm hàng để thêm").fill("ong21");
  await page.getByLabel("Tìm hàng để thêm").press("Enter");
  const line = page.getByRole("group", { name: "Ống PVC 21 Bình Minh" });
  await line.getByLabel("Đơn vị").selectOption({ label: "bó" });
  await line.getByLabel("Số lượng").fill("2");
  await line.getByLabel("Giá nhập").fill("300000");
  await line.getByLabel("Giá nhập").press("Enter");
  await expect(line).toContainText("Để trống thì lấy 20 cây theo quy đổi");
  // Số cân gõ sai kiểu thì phải báo, không âm thầm lấy theo quy đổi
  await line.getByLabel("Số cây thực tế").fill("1.234,5");
  expect(await line.getByLabel("Số cây thực tế").evaluate((input: HTMLInputElement) => input.checkValidity())).toBe(false);
  await line.getByLabel("Số cây thực tế").fill("");
  await page.getByLabel("Trả ngay").fill("100000");
  await page.getByLabel(/két ca của Dì Hoa/).check();
  await page.getByRole("button", { name: "Lưu và nhập kho" }).click();
  await expect(page.getByText(/Đã nhập kho phiếu PN-/)).toBeVisible();
  await expect(page.getByRole("row", { name: /Nhựa Bình Minh/ })).toContainText("600.000đ");
  await page.getByRole("button", { name: /^PN-/ }).click();
  const download = page.waitForEvent("download");
  await page.getByRole("dialog").getByRole("button", { name: "Tải PDF để in" }).click();
  expect((await download).suggestedFilename()).toMatch(/^phieu-nhap-PN-.*\.pdf$/);
  await page.getByRole("dialog").getByRole("button", { name: "Đóng" }).click();

  await open(page, "Trả nhà cung cấp");
  await page.getByRole("link", { name: "Lập phiếu trả" }).click();
  await page.getByLabel("Nhà cung cấp", { exact: true }).selectOption({ label: "Nhựa Bình Minh" });
  await page.getByLabel("Lý do trả").fill("Ống nứt");
  await page.getByLabel("Tìm hàng để thêm").fill("ong 21");
  await page.getByRole("button", { name: /Ống PVC 21/ }).first().click();
  await page.getByRole("group", { name: "Ống PVC 21 Bình Minh" }).getByLabel("Giá trả").fill("30000");
  await page.getByRole("button", { name: "Lưu phiếu trả" }).click();
  await expect(page.getByRole("row", { name: /Nhựa Bình Minh/ })).toContainText("30.000đ");

  await open(page, "Nợ nhà cung cấp");
  await page.getByRole("button", { name: "Nhựa Bình Minh" }).click();
  const sheet = page.getByRole("dialog");
  await expect(sheet.getByText("Còn phải trả 470.000đ")).toBeVisible();
  await sheet.getByRole("button", { name: "Trả nợ" }).click();
  await sheet.getByRole("button", { name: "Trả hết 470.000đ" }).click();
  await sheet.getByLabel("Chuyển khoản").check();
  await sheet.getByRole("button", { name: "Lưu phiếu chi" }).click();
  await expect(sheet.getByText(/Đã trả 470.000đ, phiếu chi/)).toBeVisible();
  await expect(sheet.getByText("Không còn khoản nào.")).toBeVisible();
  await expect(sheet.getByRole("row", { name: "Nợ cuối kỳ 0đ" })).toBeVisible();
});

test("kiểm kho giấu số trên sổ, duyệt xong tồn kho đổi theo", async ({ page }) => {
  await open(page, "Kiểm kho");
  await page.getByRole("button", { name: "Bắt đầu kiểm" }).click();
  await page.getByRole("dialog").getByLabel("Chỉ hàng có chữ").fill("ong 21");
  await page.getByRole("dialog").getByRole("button", { name: "Lập phiếu kiểm" }).click();
  const lines = page.getByRole("region", { name: "Các mặt hàng cần đếm" });
  await expect(lines.getByRole("columnheader", { name: "Trên sổ" })).toBeHidden();
  await page.getByLabel(/^Số đếm được của/).fill("abc");
  await expect(page.getByText("Số đếm phải là số không âm")).toBeVisible();
  await page.getByLabel(/^Số đếm được của/).fill("17,5");
  await page.getByRole("button", { name: "Lưu 1 dòng vừa nhập" }).click();
  await expect(page.getByText("Đã lưu số đếm.")).toBeVisible();
  await page.getByLabel("Hiện số trên sổ").check();
  await expect(lines.getByRole("row", { name: /Ống PVC 21/ })).toContainText("-1,5");
  await page.getByRole("button", { name: "Duyệt và điều chỉnh kho" }).click();
  await expect(page.getByText("Đã duyệt. Tồn kho đã điều chỉnh theo số đếm.")).toBeVisible();
  await open(page, "Tồn kho");
  await expect(page.getByRole("row", { name: /Ống PVC 21/ })).toContainText("17,5");
});

test("xem nợ khách và xóa phần nợ lẻ", async ({ page }) => {
  const customer = (await (await counter.get("/api/v1/customers?search=tu")).json())[0];
  await counter.put("/api/v1/cart/customer", { data: { customerId: customer.id } });
  const { total } = await (await counter.post("/api/v1/cart/items", { data: { productId: product.id, productUnitId: product.units[0].id, quantity: 1 } })).json();
  const sold = await counter.post("/api/v1/cart/checkout", { headers: { "Idempotency-Key": crypto.randomUUID() }, data: { expectedTotal: total, payments: [] } });
  expect(sold.ok(), await sold.text()).toBe(true);

  await open(page, "Khách nợ");
  await page.getByRole("button", { name: "Anh Tư" }).click();
  const sheet = page.getByRole("dialog");
  await expect(sheet.getByText("Đang nợ 36.000đ")).toBeVisible();
  await sheet.getByRole("button", { name: "Xóa nợ" }).click();
  await sheet.getByLabel(/^Số tiền xóa/).fill("6000");
  await sheet.getByLabel("Lý do").fill("Bớt tiền lẻ");
  await sheet.getByRole("button", { name: "Xóa nợ" }).click();
  await expect(sheet.getByText("Đang nợ 30.000đ")).toBeVisible();
  const download = page.waitForEvent("download");
  await sheet.getByRole("button", { name: "Tải bảng đối chiếu" }).click();
  expect((await download).suggestedFilename()).toMatch(/^doi-chieu-.*\.pdf$/);
});

test("nhập Excel phải xem trước, nhập lại không thêm trùng", async ({ page }) => {
  await open(page, "Nhập, xuất Excel");
  const download = page.waitForEvent("download");
  await page.getByRole("button", { name: "Tải file mẫu" }).click();
  const template = await (await download).path();
  const choose = () => page.getByLabel("File Excel (.xlsx)").setInputFiles({ name: "hang.xlsx", mimeType: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", buffer: readFileSync(template) });
  await choose();
  await page.getByRole("button", { name: /^Nhập \d+ dòng$/ }).click();
  await expect(page.getByText(/^Đã nhập \d+ dòng\.$/)).toBeVisible();
  await choose();
  await expect(page.getByRole("button", { name: "Nhập 0 dòng" })).toBeDisabled();
  await page.getByLabel("File Excel (.xlsx)").setInputFiles({ name: "hong.xlsx", mimeType: "application/octet-stream", buffer: Buffer.from("không phải excel") });
  await expect(page.getByText("Không đọc được file")).toBeVisible();
  const report = page.waitForEvent("download");
  await page.getByRole("button", { name: "Doanh thu và lãi" }).click();
  expect((await report).suggestedFilename()).toMatch(/\.xlsx$/);
});

test("tạo thu ngân, sửa cài đặt và xem nhật ký", async ({ page, playwright, baseURL }) => {
  await open(page, "Người dùng");
  await page.getByRole("button", { name: "Thêm người dùng" }).click();
  const sheet = page.getByRole("dialog");
  await sheet.getByLabel("Tên người dùng").fill("Chị Lan");
  await sheet.getByLabel("Tên đăng nhập").fill("lan");
  await sheet.getByLabel("Mật khẩu").fill("thungan1");
  await expect(sheet.getByLabel("Bán hàng", { exact: true })).toBeChecked();
  await expect(sheet.getByLabel("Xem báo cáo")).not.toBeChecked();
  await sheet.getByRole("button", { name: "Lưu tài khoản" }).click();
  await expect(page.getByRole("row", { name: /Chị Lan/ })).toContainText("6 quyền");
  const lan = await playwright.request.newContext({ baseURL });
  const { token } = await (await lan.post("/api/v1/session", { data: { username: "lan", password: "thungan1" } })).json();
  expect((await lan.get("/api/v1/users", { headers: { Authorization: `Bearer ${token}` } })).status()).toBe(403);

  await open(page, "Cài đặt");
  await page.getByLabel("Tên cửa hàng").fill("Vật tư Dì Hoa");
  await page.getByRole("button", { name: "Lưu cài đặt" }).click();
  await expect(page.getByText("Đã lưu cài đặt.")).toBeVisible();
  const store = await (await counter.get("/api/v1/store")).json();
  expect(store).toMatchObject({ name: "Vật tư Dì Hoa", cashFloat: 1_765_000 }); // các mục khác giữ nguyên

  await open(page, "Nhật ký thao tác");
  await page.getByLabel("Việc đã làm").selectOption({ label: "Thêm, sửa người dùng" });
  await expect(page.getByRole("region", { name: "Nhật ký thao tác" }).getByRole("row")).toHaveCount(2);
  await expect(page.getByRole("region", { name: "Nhật ký thao tác" })).not.toContainText("thungan1");
});

test("đăng xuất rồi thì phải đăng nhập lại", async ({ page }) => {
  await page.getByRole("button", { name: "Đăng xuất" }).click();
  await expect(page).toHaveURL(/\/login\//);
  await page.goto("/invoices/");
  await expect(page).toHaveURL(/\/login\/\?next=/);
});
