/** Danh sách endpoint viết tay cho tài liệu, và phần đối chiếu với code để không thiếu, không thừa. */
import { readFileSync, readdirSync } from "node:fs";

type Verb = "GET" | "POST" | "PUT" | "PATCH" | "DELETE";
/** Dấu hiệu: "quầy" chỉ làm tại cửa hàng, "khóa" phải kèm Idempotency-Key. */
type Endpoint = [verb: Verb, path: string, does: string, permission: string, mark?: string];

const SHOP = "Quầy";
const KEY = "Khóa";
const BOTH = "Quầy, Khóa";

export const ENDPOINTS: [group: string, rows: Endpoint[]][] = [
  ["Phiên đăng nhập và lần chạy đầu", [
    ["GET", "/setup", "Đã có tài khoản nào chưa", "Không cần đăng nhập"],
    ["POST", "/setup", "Tạo tài khoản chủ cửa hàng, chỉ khi chưa có ai", "Không cần đăng nhập", SHOP],
    ["POST", "/session", "App đăng nhập, nhận token", "Không cần đăng nhập", SHOP],
    ["POST", "/session/web", "Web đăng nhập, nhận cookie", "Không cần đăng nhập"],
    ["GET", "/session", "Tôi là ai, có quyền gì", "Đã đăng nhập"],
    ["DELETE", "/session", "Đăng xuất", "Đã đăng nhập"],
    ["PUT", "/session/password", "Đổi mật khẩu của mình", "Đã đăng nhập"],
    ["GET", "/store", "Tên cửa hàng và phần cài đặt app cần để in", "Đã đăng nhập"],
  ]],
  ["Giỏ hàng và đơn treo", [
    ["GET", "/cart", "Đơn đang bán của tôi", "SellAtCounter", SHOP],
    ["DELETE", "/cart", "Bỏ cả giỏ", "SellAtCounter", SHOP],
    ["POST", "/cart/items", "Thêm hàng", "SellAtCounter", SHOP],
    ["PATCH", "/cart/items/{lineId}", "Đổi số lượng hoặc đơn vị", "SellAtCounter", SHOP],
    ["DELETE", "/cart/items/{lineId}", "Xóa một dòng", "SellAtCounter", SHOP],
    ["PUT", "/cart/customer", "Chọn khách, tính lại giá", "SellAtCounter", SHOP],
    ["PUT", "/cart/delivery", "Chọn công trình, người nhận", "SellAtCounter", SHOP],
    ["POST", "/cart/hold", "Treo đơn", "SellAtCounter", SHOP],
    ["POST", "/cart/checkout", "Thanh toán, trả về hóa đơn", "SellAtCounter", BOTH],
    ["GET", "/held-orders", "Các đơn đang treo của tôi", "SellAtCounter", SHOP],
    ["POST", "/held-orders/{orderId}/resume", "Lấy lại đơn", "SellAtCounter", SHOP],
    ["DELETE", "/held-orders/{orderId}", "Bỏ đơn treo", "SellAtCounter", SHOP],
  ]],
  ["Hàng hóa, giá, khuyến mãi", [
    ["GET", "/products", "Tìm hàng để thêm vào đơn", "Đã đăng nhập"],
    ["GET", "/products/scan", "Tìm đúng một món theo mã vạch hoặc mã hàng", "Đã đăng nhập"],
    ["GET", "/products/lookup", "Danh sách của màn hình Tra cứu, có phân trang", "Đã đăng nhập"],
    ["GET", "/products/categories", "Nhóm hàng để lọc ở quầy", "Đã đăng nhập"],
    ["GET", "/products/{id}/info", "Thông tin một món cho quầy, không có giá vốn", "Đã đăng nhập"],
    ["GET", "/products/{id}", "Đầy đủ một món để sửa", "ManageProducts hoặc ChangePrices"],
    ["GET", "/products/{id}/price-history", "Lịch sử giá", "ManageProducts hoặc ChangePrices"],
    ["POST", "/products", "Thêm mặt hàng", "ManageProducts"],
    ["PUT", "/products/{id}", "Sửa mặt hàng", "ManageProducts"],
    ["PUT", "/products/{id}/prices", "Đặt giá", "ChangePrices"],
    ["POST", "/bulk-price-changes/preview", "Xem trước đổi giá hàng loạt", "ChangePrices"],
    ["POST", "/bulk-price-changes", "Áp dụng đổi giá hàng loạt", "ChangePrices"],
    ["GET", "/catalog", "Nhóm hàng và thương hiệu", "Một trong ManageProducts, ChangePrices, ViewReports, AdjustStock"],
    ["GET", "/categories/{id}/products", "Hàng trong một nhóm", "Như trên"],
    ["POST", "/categories", "Thêm nhóm hàng", "ManageProducts"],
    ["POST", "/brands", "Thêm thương hiệu", "ManageProducts"],
    ["GET", "/promotions", "Các chương trình khuyến mãi", "ChangePrices"],
    ["POST", "/promotions", "Thêm chương trình", "ChangePrices"],
    ["PUT", "/promotions/{id}", "Sửa hoặc tắt chương trình", "ChangePrices"],
  ]],
  ["Khách hàng và nhà cung cấp", [
    ["GET", "/customers", "Tìm khách", "Một trong SellAtCounter, ProcessReturns, CollectDebt, ManageCustomers"],
    ["GET", "/customers/{id}", "Một khách", "Như trên"],
    ["GET", "/customers/{id}/credit", "Nợ hiện tại, hạn mức còn lại, nợ cũ nhất", "Như trên"],
    ["GET", "/customers/{id}/projects", "Các công trình", "Như trên"],
    ["POST", "/customers/quick", "Thêm nhanh tại quầy, hạn mức 0đ", "SellAtCounter", SHOP],
    ["POST", "/customers", "Thêm khách", "ManageCustomers"],
    ["PUT", "/customers/{id}", "Sửa khách, hạn mức", "ManageCustomers"],
    ["POST", "/customers/{id}/projects", "Thêm công trình", "ManageCustomers"],
    ["GET", "/suppliers", "Tìm nhà cung cấp", "ManageSuppliers hoặc ReceiveGoods"],
    ["POST", "/suppliers", "Thêm nhà cung cấp", "ManageSuppliers"],
    ["PUT", "/suppliers/{id}", "Sửa nhà cung cấp", "ManageSuppliers"],
  ]],
  ["Hóa đơn và khách trả hàng", [
    ["GET", "/invoices", "Tìm hóa đơn", "ViewInvoices hoặc ProcessReturns"],
    ["GET", "/invoices/{id}", "Chi tiết hóa đơn", "ViewInvoices hoặc ProcessReturns"],
    ["GET", "/invoices/{id}/returnable", "Mỗi dòng còn được trả bao nhiêu", "ProcessReturns"],
    ["POST", "/invoices/{id}/print", "Lấy nội dung để in ở quầy, tăng số lần in", "SellAtCounter hoặc ViewInvoices"],
    ["POST", "/invoices/{id}/pdf", "Tải PDF, cũng tính là một lần in", "ViewInvoices"],
    ["POST", "/invoices/{id}/cancel", "Hủy, kèm lý do và nguồn tiền hoàn", "CancelCompletedInvoice", KEY],
    ["GET", "/shifts/open", "Các ca đang mở, để chọn két", "CancelCompletedInvoice hoặc ReceiveGoods"],
    ["GET", "/returns", "Các phiếu khách trả hàng", "ViewInvoices hoặc ProcessReturns"],
    ["POST", "/returns", "Lập phiếu khách trả hàng", "ProcessReturns", BOTH],
  ]],
  ["Công nợ", [
    ["GET", "/customer-debts", "Khách và số nợ", "CollectDebt"],
    ["GET", "/customer-debts/{id}/items", "Các khoản còn nợ của một khách", "CollectDebt"],
    ["GET", "/customer-debts/{id}/statement", "Sao kê theo ngày", "CollectDebt"],
    ["GET", "/customer-debts/{id}/statement/pdf", "Sao kê PDF", "CollectDebt"],
    ["POST", "/customer-debts/{id}/write-offs", "Xóa nợ, kèm lý do", "CollectDebt và WriteOffDebt", KEY],
    ["POST", "/debt-receipts", "Thu nợ tại quầy", "CollectDebt", BOTH],
    ["GET", "/debt-receipts/{id}", "Nội dung phiếu thu để in", "CollectDebt", SHOP],
    ["GET", "/supplier-debts", "Nhà cung cấp và số nợ", "ReceiveGoods"],
    ["GET", "/supplier-debts/{id}/items", "Các khoản còn nợ", "ReceiveGoods"],
    ["GET", "/supplier-debts/{id}/statement", "Sao kê theo ngày", "ReceiveGoods"],
    ["GET", "/supplier-debts/{id}/statement/pdf", "Sao kê PDF", "ReceiveGoods"],
    ["POST", "/supplier-debts/{id}/payments", "Trả nợ, kèm nguồn tiền", "ReceiveGoods", KEY],
    ["GET", "/supplier-payments/{id}/pdf", "Phiếu chi PDF", "ReceiveGoods"],
  ]],
  ["Ca bán hàng", [
    ["PUT", "/shifts/current", "Lấy ca đang mở, chưa có thì mở", "ManageShift", SHOP],
    ["GET", "/shifts/current/expenses", "Các khoản chi vặt mình đã ghi trong ca", "ManageShift", SHOP],
    ["POST", "/shifts/current/expenses", "Ghi chi vặt", "ManageShift", BOTH],
    ["POST", "/shifts/current/expenses/{number}/cancel", "Hủy khoản chi ghi nhầm, bắt buộc có lý do", "ManageShift", BOTH],
    ["POST", "/shifts/current/close", "Kết toán, trả về phiếu kết toán", "ManageShift", BOTH],
  ]],
  ["Nhập hàng và kiểm kho", [
    ["GET", "/purchases", "Các phiếu nhập", "ReceiveGoods"],
    ["GET", "/purchases/{id}", "Chi tiết phiếu nhập", "ReceiveGoods"],
    ["GET", "/purchases/{id}/pdf", "Phiếu nhập PDF", "ReceiveGoods"],
    ["POST", "/purchases", "Nhập hàng", "ReceiveGoods", KEY],
    ["GET", "/product-units/{id}/last-cost", "Giá nhập lần trước", "ReceiveGoods"],
    ["GET", "/supplier-returns", "Các phiếu trả nhà cung cấp", "ReceiveGoods"],
    ["POST", "/supplier-returns", "Trả hàng nhà cung cấp", "ReceiveGoods", KEY],
    ["GET", "/stock-counts", "Các phiếu kiểm kho", "AdjustStock"],
    ["GET", "/stock-counts/{id}", "Chi tiết phiếu kiểm", "AdjustStock"],
    ["GET", "/stock-counts/{id}/pdf", "Phiếu PDF, có bản để trống cho người đi đếm", "AdjustStock"],
    ["POST", "/stock-counts", "Tạo phiếu, chụp tồn trên sổ", "AdjustStock"],
    ["PUT", "/stock-counts/{id}/counts", "Lưu số đếm", "AdjustStock"],
    ["POST", "/stock-counts/{id}/approve", "Duyệt, điều chỉnh kho", "AdjustStock và ApproveStockCount"],
    ["POST", "/stock-counts/{id}/cancel", "Hủy phiếu", "AdjustStock"],
  ]],
  ["Báo cáo và kiểm soát", [
    ["GET", "/reports/dashboard", "Tổng quan", "ViewReports"],
    ["GET", "/reports/sales", "Doanh thu theo ngày và mặt hàng", "ViewReports"],
    ["GET", "/reports/stock", "Tồn kho", "ViewReports"],
    ["GET", "/reports/debt-aging", "Tuổi nợ khách hoặc nhà cung cấp", "ViewReports"],
    ["GET", "/counter-actions", "Nhật ký tại quầy", "ViewAuditLog"],
    ["GET", "/shift-reviews", "Các ca và dấu hiệu cần xem lại", "ViewAuditLog"],
    ["GET", "/shift-reviews/{shiftId}/expenses", "Từng khoản chi vặt của một ca, cả khoản đã hủy", "ViewAuditLog"],
    ["GET", "/audit-log", "Nhật ký thao tác", "ViewAuditLog"],
  ]],
  ["Hệ thống", [
    ["GET", "/users", "Danh sách người dùng", "ManageUsers"],
    ["POST", "/users", "Thêm người dùng", "ManageUsers"],
    ["PUT", "/users/{id}", "Sửa quyền, khóa, đặt lại mật khẩu", "ManageUsers"],
    ["GET", "/backups", "30 bản sao lưu gần nhất", "ManageBackup"],
    ["POST", "/backups", "Sao lưu ngay", "ManageBackup"],
    ["GET", "/report-copy", "Tình trạng bản sao trên cloud", "ManageBackup"],
    ["POST", "/report-copy", "Gửi bản sao ngay", "ManageBackup"],
    ["GET", "/settings", "Đọc cài đặt", "ManageSettings"],
    ["PUT", "/settings", "Lưu cài đặt", "ManageSettings"],
    ["GET", "/imports/{kind}/template", "Tệp Excel mẫu", "ImportData"],
    ["POST", "/imports/{kind}/preview", "Kiểm tra tệp, chưa ghi gì", "ImportData"],
    ["POST", "/imports/{kind}", "Nhập tệp", "ImportData"],
    ["GET", "/exports/{kind}", "Xuất Excel", "ImportData"],
    ["POST", "/sample-data", "Thêm dữ liệu mẫu", "ImportData"],
  ]],
];

const API = `${import.meta.dirname}/../../src/HardwareHub.Api/Endpoints/`;

/** Đọc các dòng MapGet, MapPost... trong code. Nhóm đọc công nợ dùng chung cho khách và nhà cung cấp. */
function routesInCode(): string[] {
  return readdirSync(API).filter((name) => name.endsWith(".cs")).flatMap((name) => {
    const text = readFileSync(API + name, "utf8");
    const groups = new Map([["api", [""]], ["debts", ["/customer-debts", "/supplier-debts"]]]);
    for (const [, variable, path] of text.matchAll(/var (\w+) = api\.MapGroup\("([^"]*)"\)/g)) groups.set(variable, [path]);
    return [...text.matchAll(/(\w+)\.Map(Get|Post|Put|Patch|Delete)\("([^"]*)"/g)].flatMap(([, group, verb, path]) =>
      groups.get(group)!.map((base) => `${verb.toUpperCase()} ${base}${path === "/" ? "" : path}`.replace(/:guid/g, "")));
  });
}

export function checkEndpoints(): number {
  const real = routesInCode();
  const written = ENDPOINTS.flatMap(([, rows]) => rows.map(([verb, path]) => `${verb} ${path}`));
  const wrong = [
    ...real.filter((route) => !written.includes(route)).map((route) => `${route}: chưa có trong tài liệu`),
    ...written.filter((route) => !real.includes(route)).map((route) => `${route}: không còn trong code`),
  ];
  if (wrong.length > 0 || new Set(written).size !== written.length) throw new Error(`api.ts không khớp API:\n${wrong.join("\n")}`);
  return written.length;
}
