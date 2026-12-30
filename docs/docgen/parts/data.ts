import { ENDPOINTS, checkEndpoints } from "../api.ts";
import { bullets, code, diagram, h1, h2, h3, lead, note, p, table, type Block } from "../lib.ts";
import { MIGRATION_NAMES, SCHEMA } from "../schema.ts";
import { TABLES } from "../tables.ts";

const NEW_TABLES: Record<string, string> = {
  InitialCreate: "Các bảng gốc: hàng, giá, khách, bán, nhập, kho, nợ, ca, người dùng",
  AuditLog: "Nhật ký thao tác",
  Returns: "Khách trả hàng, trả nhà cung cấp",
  StockCounts: "Kiểm kho",
  Quotations: "Báo giá (đã bỏ)",
  Deliveries: "Giao hàng (đã bỏ)",
  CategoryCodePrefix: "Hai số đầu của mã hàng theo nhóm",
  ShiftCashCount: "Số tờ từng mệnh giá khi kết toán",
  Promotions: "Khuyến mãi",
  UserPermissions: "Quyền riêng cho từng người",
  RemoveQuotationsAndDeliveries: "Xóa bảng Báo giá, Giao hàng",
  CounterOrdersAndApi: "Đơn tại quầy, nhật ký tại quầy, phiên đăng nhập, chống gửi trùng",
  InvoiceRefundSource: "Nguồn tiền hoàn khi hủy hóa đơn",
  PriceRoundingFrom100k: "Chỉ làm tròn 1.000đ với giá từ 100.000đ",
  RemoveUnusedColumns: "Bỏ 6 cột không còn dùng: Users.MaxDiscountPercent, Shifts.ConfirmedBy, Shifts.VarianceNote, Categories.ParentId, CustomerProjects.IsClosed, PurchaseReceipts.Note",
  IndexesForReading: "Thêm index cho báo cáo, danh sách và giỏ hàng; không đổi dữ liệu",
};

const columnCount = TABLES.reduce((sum, t) => sum + t.columns.length, 0);
const date = (at: string) => `${at.slice(6, 8)}/${at.slice(4, 6)}/${at.slice(0, 4)}`;

/** Gom theo bảng để bảng tra cứu gọn hơn. */
const byTable = <T,>(items: T[], tableOf: (item: T) => string, text: (item: T) => string): string[][] =>
  [...Map.groupBy(items, tableOf)].sort(([a], [b]) => a.localeCompare(b)).map(([name, rows]) => [`\`${name}\``, rows.map(text).join("\n")]);

export const database = (): Block[] => [
  h1("6. Thiết kế cơ sở dữ liệu"),
  p(`SQL Server, một cơ sở dữ liệu tên \`HardwareHub\`, ${TABLES.length} bảng, ${columnCount} cột, chia theo schema tương ứng với module. Máy chủ tự tạo và nâng cấp bảng khi khởi động, không cần chạy script tay.`),
  h2("6.1. Quy ước"),
  ...table(["Chủ đề", "Quy ước"], [
    ["Khóa chính", "`Id` kiểu `uniqueidentifier`, Guid v7 do Domain sinh. Riêng `system.AuditLog` dùng số tự tăng; ba bảng còn lại của schema `system` dùng khóa tự nhiên như tên cài đặt, tiền tố và năm"],
    ["Tiền", "`bigint`, đơn vị đồng. Không có phần lẻ"],
    ["Giá vốn", "`decimal(18,4)`, vì là số bình quân"],
    ["Số lượng", "`decimal(18,3)`, đủ cho kg và mét"],
    ["Ngày giờ", "`datetime2`, giờ Việt Nam. Ngày không có giờ dùng `date`"],
    ["Loại, trạng thái", "`int`, theo enum trong code. Chỉ thêm giá trị mới ở cuối, không đánh số lại"],
    ["Sửa cùng lúc", "Cột `RowVersion` kiểu `rowversion` ở các đối tượng chính"],
    ["Xóa", "Không xóa chứng từ. Bảng con xóa theo bảng cha (chỉ xảy ra khi sửa phiếu chưa chốt), khóa ngoại khác thì chặn xóa"],
    ["Chụp lại", "Dòng hóa đơn lưu tên hàng, đơn vị, hệ số, giá lúc bán, nên có vài cột trùng với bảng hàng hóa. Đây là chủ ý"],
    ["Ràng buộc", "Quy tắc nghiệp vụ nằm trong Domain, không dùng trigger hay CHECK. Cơ sở dữ liệu giữ khóa, index duy nhất và khóa ngoại"],
  ], [0.9, 3.6]),
  h2("6.2. Sơ đồ quan hệ"),
  lead("Bốn sơ đồ dưới sinh tự động từ mô hình của EF Core. Dấu `?` sau tên cột nghĩa là được để trống. Để hình dễ nhìn, đường nối tới bảng hàng hóa và bảng người dùng chỉ vẽ ở sơ đồ của chúng."),
  ...diagram("erd-catalog", "Quan hệ: hàng hóa và giá"),
  ...diagram("erd-sales", "Quan hệ: bán hàng"),
  ...diagram("erd-stock", "Quan hệ: nhập hàng và kho"),
  ...diagram("erd-money", "Quan hệ: đối tác, công nợ, ca, người dùng"),
  h2("6.3. Quan hệ cần hiểu"),
  ...bullets([
    "Mặt hàng có nhiều đơn vị, mã vạch và dòng giá; thuộc một nhóm hàng và có thể có thương hiệu.",
    "Đơn tại quầy khi thanh toán thì trỏ tới một hóa đơn. Hóa đơn có nhiều dòng hàng, nhiều khoản thanh toán và thuộc một ca.",
    "Ca có nhiều khoản tiền vào và ra, thuộc một thu ngân.",
    "Khoản nợ và phiếu thu chi nối nhau qua bảng phân bổ, vì một phiếu thu trả được nhiều khoản nợ và ngược lại.",
    "Khoản nợ và sổ kho trỏ về chứng từ gốc bằng `SourceDocumentId`, **không có khóa ngoại**, vì chứng từ gốc thuộc nhiều loại bảng. Tương tự với `DebtItems.PartyId` (khách hoặc nhà cung cấp).",
    "`SalesReturnLines.InvoiceLineId`, `PriceEntries.CustomerId` và `SalesInvoices.CustomerProjectId` cũng chỉ là mã tham chiếu, Domain tự kiểm tra.",
  ]),
  h2("6.4. Danh sách bảng"),
  ...table(["Bảng", "Nội dung", "Số cột"], TABLES.map((t) => [`\`${t.name}\``, t.about, String(t.columns.length)]), [2, 2.7, 0.5]),
  h2("6.5. Từ điển dữ liệu"),
  p("Khi sinh tài liệu, phần này được đối chiếu với mô hình của EF Core. Thiếu cột, thừa cột hay sai kiểu thì không sinh được tài liệu."),
  ...TABLES.flatMap((t) => [
    h3(t.name),
    lead(t.stores),
    lead(`**Ghi khi:** ${t.writtenBy} **Dùng ở:** ${t.usedBy}`),
    ...table(["Cột", "Kiểu", "Ý nghĩa"], t.columns, [1.6, 1.7, 2.2]),
  ]),
  h2("6.6. Giá trị của các cột loại và trạng thái"),
  ...table(["Tên trong code", "Cột", "Giá trị"], [
    ["PriceTier", "PriceEntries.Tier, Customers.Tier", "1 Lẻ, 2 Thợ, 3 Nhà thầu, 4 Đại lý"],
    ["PriceSource", "SalesInvoiceLines.PriceSource", "1 Giá riêng, 2 Giá nhóm, 3 Giá lẻ, 4 Nhập tay (không còn dùng), 5 Khuyến mãi"],
    ["PromotionKind", "Promotions.Kind", "1 Phần trăm, 2 Số tiền trên đơn vị gốc"],
    ["CounterOrderStatus", "CounterOrders.Status", "1 Đang bán, 2 Đang treo, 3 Đã thanh toán, 4 Đã bỏ"],
    ["CounterActionKind", "CounterActions.Kind", "1 Thêm hàng, 2 Tăng số lượng, 3 Giảm số lượng, 4 Xóa dòng, 5 Bỏ cả giỏ, 6 Bỏ đơn treo, 7 Đổi khách, 8 Đổi đơn vị, 9 In lại, 10 Treo đơn, 11 Lấy lại đơn"],
    ["SalesInvoiceStatus", "SalesInvoices.Status", "1 Nháp, 3 Đã chốt, 4 Đã hủy (2 đã bỏ)"],
    ["PaymentMethod", "SalesPayments.Method, CashTransactions.Method, DebtPayments.Method, PurchaseReceipts.PaymentMethod", "1 Tiền mặt, 2 Chuyển khoản, 3 MoMo, 4 ZaloPay"],
    ["MoneySource", "SalesInvoices.RefundedFrom", "1 Két của ca, 2 Nguồn khác"],
    ["RefundMethod", "SalesReturns.RefundMethod, PurchaseReturns.RefundMethod", "1 Tiền mặt, 2 Chuyển khoản, 3 Trừ vào nợ"],
    ["ShiftStatus", "Shifts.Status", "1 Đang mở, 2 Đã kết toán (3 đã bỏ)"],
    ["CashCategory", "CashTransactions.Category", "1 Bán hàng, 2 Thu nợ, 4 Trả nhà cung cấp, 5 Chi vặt (chiều vào là hủy khoản chi), 6 Hoàn tiền khách, 7 Nhà cung cấp hoàn tiền, 9 Khác"],
    ["CashDirection", "CashTransactions.Direction", "1 Vào, -1 Ra"],
    ["StockMovementType", "StockMovements.Type", "1 Tồn đầu kỳ, 2 Nhập hàng, 3 Bán, 4 Khách trả, 5 Trả nhà cung cấp, 6 Hủy hóa đơn, 7 Điều chỉnh"],
    ["StockCountStatus", "StockCounts.Status", "1 Đang đếm, 2 Đã duyệt, 3 Đã hủy"],
    ["PurchaseReceiptStatus", "PurchaseReceipts.Status", "1 Nháp, 2 Đã nhập kho, 3 Đã hủy"],
    ["PartyType", "DebtItems.PartyType, DebtPayments.PartyType", "1 Khách hàng, 2 Nhà cung cấp"],
    ["DebtSource", "DebtItems.Source", "1 Nợ đầu kỳ, 2 Hóa đơn, 3 Phiếu nhập"],
    ["DebtPaymentKind", "DebtPayments.Kind", "1 Thu hoặc trả tiền, 2 Xóa nợ, 3 Trả hàng trừ nợ"],
    ["Role", "Users.Roles", "Cộng dồn: 1 Quản trị, 2 Quản lý, 4 Thu ngân, 8 Thủ kho"],
  ].map(([name, columns, values]) => [`\`${name}\``, columns.split(/[;,] /).map((column) => `\`${column}\``).join("\n"), values]), [1.5, 2, 2.2]),
  h2("6.7. Index"),
  lead(`${SCHEMA.indexes.length} index ngoài khóa chính. Chữ “duy nhất” nghĩa là cơ sở dữ liệu chặn trùng, đó là lớp bảo vệ cuối cùng nếu code sót. Cột sau chữ “kèm” được chép sẵn vào index để danh sách và báo cáo đọc xong ngay ở đó.`),
  ...table(["Bảng", "Cột"], byTable(SCHEMA.indexes, (i) => i.table, (i) =>
    `${i.columns.join(", ")}${i.unique ? " (duy nhất)" : ""}${i.includes.length ? `, kèm ${i.includes.join(", ")}` : ""}${i.filter ? `, khi ${i.filter.replace(/[[\]]/g, "")}` : ""}`), [1.8, 2.9]),
  h2("6.8. Khóa ngoại"),
  lead(`${SCHEMA.foreignKeys.length} khóa ngoại. “Xóa theo” là bảng con đi cùng bảng cha, “chặn xóa” là không cho xóa khi còn dữ liệu liên quan.`),
  ...table(["Bảng", "Cột, trỏ tới, khi xóa"], byTable(SCHEMA.foreignKeys, (f) => f.from, (f) =>
    `${f.columns.join(", ")} tới ${f.to}, ${f.onDelete.toLowerCase()}`), [1.8, 2.9]),
  h2("6.9. Các lần thay đổi cấu trúc"),
  ...table(["Ngày", "Migration", "Nội dung"], MIGRATION_NAMES.map((m) => {
    if (!NEW_TABLES[m.name]) throw new Error(`Chưa mô tả migration ${m.name}.`);
    return [date(m.at), `\`${m.name}\``, NEW_TABLES[m.name]];
  }), [0.8, 2, 2.4]),
  h2("6.10. Bản sao trên cloud (Cloudflare D1)"),
  ...table(["Bảng", "Cột", "Ý nghĩa"], [
    ["`copy_sections`", "key TEXT, khóa chính\ncontent TEXT", "Mỗi phần báo cáo là một dòng JSON, bản mới thay trọn bản cũ. Các phần: overview, stock, customer-debts, supplier-debts, shifts, sales-2026-12 và 11 tháng trước"],
    ["`copy_manifest`", "id INTEGER, luôn bằng 1\nas_of, store_name, sections TEXT", "Một dòng duy nhất: số liệu tính đến lúc nào, tên cửa hàng, gồm những phần nào"],
  ], [1, 1.4, 2.4]),
];

export const api = (): Block[] => {
  const count = checkEndpoints();
  return [
    h1("7. Thiết kế API"),
    p(`API dạng REST, JSON, gốc \`/api/v1\`. Có ${count} endpoint, cộng thêm \`GET /health\` để kiểm tra máy chủ còn sống. Khi sinh tài liệu, danh sách dưới được đối chiếu với code.`),
    h2("7.1. Quy ước"),
    ...table(["Chủ đề", "Quy ước"], [
      ["Tên trường", "camelCase. Loại và trạng thái gửi bằng chữ, ví dụ `Cash`, `Retail`"],
      ["Xác thực app", "Đầu mục `Authorization: Bearer <token>`, token nhận khi đăng nhập"],
      ["Xác thực web", "Cookie `hh_session`: HttpOnly, SameSite=Strict, chỉ gửi cho `/api/v1`. Yêu cầu phải kèm đầu mục `X-HardwareHub-Web`"],
      ["Chống ghi trùng", "Yêu cầu có dấu Khóa phải kèm đầu mục `Idempotency-Key`, tối đa 64 ký tự. Gửi lại cùng khóa, cùng nội dung thì nhận kết quả cũ. Cùng khóa mà khác nội dung thì báo lỗi"],
      ["Chỉ tại cửa hàng", "Yêu cầu có dấu Quầy bị từ chối khi đi qua cổng từ xa (cổng gắn đầu mục `X-HardwareHub-Remote`)"],
      ["Duyệt tại quầy", "Nhận lỗi `approval_required` thì app hỏi tài khoản người duyệt và gửi lại kèm trường `approval`"],
      ["Danh sách", "Có tham số `take` thì trong khoảng 1 đến 200. Nhật ký thao tác tối đa 1.000 dòng, nhật ký tại quầy tối đa 2.000 dòng"],
      ["Bộ nhớ đệm", "Mọi trả lời có `Cache-Control: no-store`"],
      ["Nén", "Chỉ nén trả lời đi ra ngoài cửa hàng (có đầu mục `X-HardwareHub-Remote`)"],
    ], [1, 3.6]),
    h2("7.2. Lỗi trả về"),
    lead("Lỗi theo chuẩn ProblemDetails, có thêm trường `code` cho máy đọc và `detail` tiếng Việt cho người đọc."),
    ...code('HTTP/1.1 422 Unprocessable Entity\n{\n  "title": "Unprocessable Entity",\n  "status": 422,\n  "detail": "Đơn chưa có hàng.",\n  "code": "rule",\n  "traceId": "00-adb5..."\n}'),
    ...table(["Mã HTTP", "code", "Khi nào"], [
      ["400", "`validation`", "Dữ liệu nhập thiếu hoặc sai, `detail` gom mọi lỗi"],
      ["401", "`unauthenticated`", "Chưa đăng nhập, phiên hết hạn hoặc đã bị hủy"],
      ["403", "`forbidden`", "Không có quyền, sai mật khẩu, tài khoản bị khóa, việc của quầy làm từ xa"],
      ["404", "`not_found`", "Không có dữ liệu này"],
      ["409", "`conflict`", "Người khác vừa sửa, hoặc đang có thao tác khác trên cùng chứng từ. Tải lại rồi làm lại"],
      ["422", "`rule`", "Vi phạm quy tắc nghiệp vụ"],
      ["422", "`approval_required`", "Cần người có quyền duyệt"],
      ["500", "`unexpected`", "Lỗi không lường trước, chi tiết chỉ ghi trong log"],
      ["503", "`starting`", "Máy chủ đang khởi động hoặc đang nâng cấp cơ sở dữ liệu"],
    ], [0.7, 1.2, 3]),
    h2("7.3. Danh sách endpoint"),
    p("Cột cuối: **Quầy** là chỉ làm tại cửa hàng, **Khóa** là phải kèm `Idempotency-Key`."),
    ...ENDPOINTS.flatMap(([group, rows]) => [
      h3(group),
      ...table(["Endpoint", "Làm gì", "Quyền", "Dấu"], rows.map(([verb, path, does, permission, mark]) => [`\`${verb} ${path}\``, does, permission, mark ?? ""]), [2.4, 1.6, 1.6, 0.6]),
    ]),
    ...note("`GET /invoices/{id}` và phần tìm hàng không trả giá vốn. Báo cáo chỉ trả giá vốn và lãi khi người gọi có quyền `ViewCostAndProfit`."),
    h2("7.4. API trên cloud"),
    ...table(["Worker", "Endpoint", "Làm gì"], [
      ["gateway", "`/api/v1/*`", "Kiểm danh tính Access, bỏ các đầu mục không được mang theo, gắn dấu từ xa, chuyển về máy cửa hàng. Chờ đọc 15 giây, chờ ghi 90 giây"],
      ["gateway", "`GET /api/copy`, `GET /api/copy/{key}`", "Đọc danh sách phần và từng phần của bản sao, chỉ email chủ cửa hàng"],
      ["gateway", "Còn lại", "Trang web tĩnh"],
      ["ingest", "`PUT /sections/{key}`", "Nhận một phần, tối đa 1,9 MB, cần khóa gửi"],
      ["ingest", "`PUT /manifest`", "Chốt bản sao, xóa phần không còn trong danh sách. Thiếu phần thì trả 409"],
    ], [0.7, 1.4, 3]),
    ...table(["Mã lỗi riêng của cloud", "Nghĩa"], [
      ["`access_required` (403)", "Chưa qua Cloudflare Access hoặc danh tính không hợp lệ"],
      ["`shop_offline` (503)", "Máy cửa hàng đang tắt hoặc mất mạng"],
      ["`no_copy` (404)", "Chưa có bản sao nào"],
      ["`read_only` (405)", "Bản sao chỉ để xem"],
      ["`incomplete` (409), `too_large` (413)", "Bên gửi thiếu phần hoặc gửi phần quá lớn"],
    ], [1.4, 2.6]),
  ];
};
