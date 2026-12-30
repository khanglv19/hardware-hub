# Kiến trúc phần mềm HardwareHub

*Plumbing, Electrical & Hardware Supply Management System · Hệ thống Quản lý Vật tư Điện nước & Kim khí*

Phần mềm quản lý cửa hàng sắt thép & điện nước, tách từ một app desktop thành **Client–Server 3 tầng**:
app tính tiền (WinUI 3) ở quầy → **máy chủ API** (ASP.NET Core, dịch vụ Windows) → SQL Server. Cả ba nằm trên máy cửa hàng nên
bán được khi mất mạng. Phần quản trị là web, do chính API phục vụ; mở từ xa qua Cloudflare, xem mục 7.

Bản thiết kế đã duyệt: https://claude.ai/artifact/7pPGtBQYy7wocSK8AytW1v

## 1. Kiểu kiến trúc

| Kiểu kiến trúc | Áp dụng thế nào | Vì sao |
|---|---|---|
| **Monolithic (Modular Monolith)** | Một tiến trình, một CSDL, một lần cài đặt. Bên trong chia thành các **module nghiệp vụ** có ranh giới rõ: Hàng hóa, Giá, Khách/NCC, Bán hàng, Nhập hàng, Kho, Công nợ, Quỹ ca, Người dùng. | Cửa hàng có một máy, vài người dùng. Microservices chỉ thêm chi phí vận hành. Chia module giúp sau này tách ra được nếu cần. |
| **Layered (N-tier)** | 4 lớp: Presentation → Application → Domain, Infrastructure cài đặt các interface của Application. Phụ thuộc chỉ đi vào trong (Domain không biết EF Core hay WinUI). | Nghiệp vụ (quy đổi đơn vị, giá vốn, công nợ) độc lập với giao diện và CSDL, test được không cần SQL Server. |
| **Event-Driven (trong tiến trình)** | Module phát **domain event** (`SaleCompleted`, `GoodsReceived`, `DebtPaymentRecorded`...). Module khác đăng ký xử lý: Kho trừ tồn, Công nợ ghi nợ, Quỹ ghi tiền vào ca. Tất cả chạy trong **cùng một transaction**. | Bán hàng không cần biết Kho hay Công nợ tồn tại. Thêm phản ứng mới (ví dụ gửi Zalo) chỉ cần thêm handler. |
| **CQRS (nhẹ)** | Ghi qua **command** (đi qua pipeline: log → phân quyền → kiểm tra dữ liệu → transaction). Đọc qua **query** dùng truy vấn tối ưu riêng, trả DTO. | Màn hình tìm hàng/báo cáo cần nhanh; thao tác ghi cần an toàn và có nhật ký. |
| **Client–Server (3 tầng)** | App ở quầy chỉ gửi món hàng và số lượng; API kiểm tra quyền, tính giá, ghi dữ liệu. API chỉ nghe ở `127.0.0.1`, không mở cổng SQL hay API ra mạng. | Thu ngân không sửa được giá hay nhật ký; web quản trị dùng chung API và nghiệp vụ. |

Không dùng: Microservices, SOA (không cần ở quy mô một máy). Log gửi được sang LogHub bằng một **sink Serilog**, tắt mặc định, không thay đổi kiến trúc.

## 2. Các lớp và project

```
src/
  HardwareHub.Domain          Lõi nghiệp vụ: aggregate, value object, domain event, domain service. Không phụ thuộc gì.
  HardwareHub.Application     Use case (command/query + handler), interface repository/dịch vụ, pipeline behavior,
                       handler cho domain event (phản ứng giữa các module).
  HardwareHub.Infrastructure  EF Core + SQL Server, repository, unit of work, cấp số chứng từ, đọc dữ liệu (read service),
                       băm mật khẩu, giờ Việt Nam.
  HardwareHub.Contracts       Quy ước API: nội dung yêu cầu, mã lỗi và HardwareHubClient mà app dùng để gọi API.
  HardwareHub.Api             ASP.NET Core minimal API, chạy như dịch vụ Windows: phiên đăng nhập, phân quyền từng yêu cầu,
                       cập nhật CSDL khi khởi động, tự sao lưu.
  HardwareHub.Printing        Vẽ hóa đơn, phiếu trả hàng, phiếu thu, phiếu kết toán ra PDF (QuestPDF); API và app dùng chung.
  HardwareHub.App             App ở quầy: WinUI 3 (MVVM, CommunityToolkit.Mvvm). Chỉ tham chiếu Contracts và Printing.
web/                          Web quản trị: Next.js 16 + TypeScript, xuất trang tĩnh; build API thì chép `web/out` vào `wwwroot`.
cloud/                        Hai Cloudflare Worker (TypeScript): cổng truy cập từ xa và nơi nhận bản sao báo cáo; bảng D1.
tests/
  HardwareHub.Domain.Tests        Unit test cho quy tắc nghiệp vụ.
  HardwareHub.Architecture.Tests  Test kiến trúc (NetArchTest): build đỏ nếu lớp phụ thuộc sai chiều.
  HardwareHub.IntegrationTests    Use case và API thật qua HTTP, chạy trên SQL Server.
```

```
 ┌──────────────── HardwareHub.App (WinUI 3) ────────────────┐
 │  View (XAML) ── x:Bind ──► ViewModel ──► HardwareHubClient │
 └──────────────────────────────┬────────────────────────────┘
                                ▼ HTTP, http://127.0.0.1:5180/api/v1
 ┌──────────────── HardwareHub.Api ──────────────────────────┐
 │  Phiên đăng nhập → quyền → endpoint → ProblemDetails       │
 └──────────────────────────────┬────────────────────────────┘
                                ▼ command / query
 ┌──────────────── HardwareHub.Application ──────────────────┐
 │  Pipeline: Log → Phân quyền → Kiểm tra → Transaction│
 │            → Chống ghi trùng → Nhật ký               │
 │  Handler use case  ·  Domain event handler          │
 │  Interface: IRepository, IUnitOfWork, IReadService  │
 └───────────────┬───────────────────────▲────────────┘
                 ▼                       │ cài đặt
 ┌──────── HardwareHub.Domain ───────┐  ┌───── HardwareHub.Infrastructure ─────┐
 │ Aggregate, Value Object,   │  │ EF Core, SQL Server,          │
 │ Domain Event, quy tắc      │◄─│ repository, read service      │
 └────────────────────────────┘  └───────────────────────────────┘
```

App không có chuỗi kết nối CSDL và không tham chiếu Infrastructure; test kiến trúc đỏ nếu thêm lại. Web quản trị gọi cùng API đó.

## 3. Mô hình nghiệp vụ (Domain)

- **Value object**: `Money` (VND, số nguyên đồng), `Quantity` (3 chữ số thập phân).
- **Aggregate** chỉ sửa được qua phương thức, tự bảo vệ quy tắc:
  - `Product`: đơn vị gốc + đơn vị quy đổi (1 cây phi 10 = 7,21 kg), nhiều mã vạch, khóa tìm kiếm không dấu.
  - `PriceEntry`: giá theo nhóm (Lẻ/Thợ/Nhà thầu/Đại lý) hoặc giá riêng của khách, có ngày hiệu lực. Không sửa, chỉ thêm → chính là lịch sử giá. Giá riêng chưa có màn hình để đặt.
  - `SalesInvoice`: tạo và chốt trong cùng một transaction khi thanh toán, sau đó chỉ hủy được. Dòng hóa đơn lưu bản chụp tên, đơn vị, hệ số, giá. Không sửa sau khi chốt.
  - `CounterOrder`: giỏ hàng và đơn treo lưu ở máy chủ. Mỗi thao tác phát sự kiện, `CounterAction` ghi lại (chỉ thêm, không sửa, không xóa).
  - `PurchaseReceipt`: phân bổ phí vận chuyển theo giá trị, cân thực tế vs barem.
  - `StockItem` + `StockMovement`: tồn kho theo đơn vị gốc, giá vốn **bình quân gia quyền**; sổ kho chỉ ghi thêm.
  - `DebtItem` + `DebtPayment`: khoản nợ mở theo chứng từ, thu nợ phân bổ **FIFO** (khoản cũ nhất trước), xóa nợ có lý do.
  - `Shift`: quỹ ca, tiền mặt lý thuyết = dự phòng đầu ca + thu − chi. Vào Bán hàng hoặc Kết toán mà chưa có ca thì ca tự mở với tiền dự phòng; kết toán lưu số tờ từng mệnh giá, chênh lệch in trên phiếu kết toán. Chi vặt là một dòng chi có số CV và nội dung; hủy thì thêm dòng ngược lại.
  - `User`: nhiều vai trò, bảng quyền theo tài liệu nghiệp vụ.
- **Domain service**: `PriceResolver` (giá riêng → giá nhóm → giá lẻ, rồi khuyến mãi nếu thấp hơn), `PriceRounding`, `PriceAdjustment` (đổi giá thép hàng loạt), `FifoAllocator`.

**Quy tắc chung**: không xóa chứng từ (chỉ hủy kèm lý do); mọi số dư (tồn kho, công nợ, quỹ) tính lại được từ chứng từ/sổ cái.

## 4. Luồng một lần bán hàng

```
ViewModel ──POST /cart/checkout (Idempotency-Key)──► API ──CheckoutOrderCommand──► Dispatcher
  └─ LoggingBehavior → AuthorizationBehavior → ValidationBehavior → TransactionBehavior (BEGIN TRAN) → IdempotencyBehavior → AuditBehavior
       └─ CheckoutOrderHandler
            ├─ lấy giỏ hàng đang mở, ca đang mở
            ├─ OrderPricer: giá riêng/nhóm/lẻ, khuyến mãi, làm tròn đơn giá và tổng đơn
            ├─ tổng khác với tổng thu ngân đang thấy thì từ chối để xem lại
            ├─ kiểm tra hạn mức nợ (chủ duyệt bằng tài khoản nếu vượt; hạn mức 0 thì không bán nợ)
            └─ SalesInvoice.Complete() ──► SaleCompleted
       UnitOfWork phát event:
            ├─ Kho:     IssueStockOnSaleCompleted      → StockItem.Issue + StockMovement
            ├─ Công nợ: OpenReceivableOnSaleCompleted  → DebtItem (nếu còn nợ)
            └─ Quỹ:     RecordSalePaymentsInShift      → Shift.Record
       SaveChanges + COMMIT (tất cả hoặc không gì cả)
```

## 5. Quyết định kỹ thuật

| Vấn đề | Quyết định |
|---|---|
| Khóa chính | Guid v7 do domain sinh (tăng theo thời gian, ít phân mảnh index). |
| Đồng thời | `rowversion` trên mọi aggregate (khóa lạc quan). Việc phải làm lần lượt trên một hóa đơn, ca, phiếu kiểm kho thì khóa bằng `sp_getapplock` (`ExclusiveRepository`), luôn khóa hóa đơn trước rồi mới tới ca. |
| Số chứng từ | Hóa đơn `20261230.0001` (đếm lại mỗi ngày), chứng từ khác `PN-2026-0001` (đếm lại mỗi năm), cấp bằng `UPDATE ... OUTPUT` trong transaction: không trùng, không nhảy số khi rollback. |
| DbContext | Mỗi thao tác một DI scope → một DbContext ngắn hạn. |
| Phiên đăng nhập | Token ngẫu nhiên, CSDL chỉ lưu mã băm, hết hạn sau 24 giờ; đổi mật khẩu hay khóa tài khoản thì các phiên khác mất hiệu lực. Sai mật khẩu 5 lần khóa 15 phút. |
| Phiên trên web | Cookie `hh_session` (HttpOnly, SameSite=Strict), JavaScript không đọc được. Yêu cầu dùng cookie phải kèm header `X-HardwareHub-Web` nên trang lạ không gọi thay được; trang có CSP. |
| Hủy hóa đơn trên web | Bắt buộc chọn nguồn tiền hoàn: két của một ca đang mở, hoặc nguồn khác. Hóa đơn đã có hàng trả lại thì không hủy được. |
| Tiền chi trên web | Trả nhà cung cấp, hoàn tiền, trả tiền nhập hàng phải chọn nguồn: két của ca đang mở (tính vào kết toán) hoặc nguồn khác (không tính). |
| Chống ghi trùng | Thanh toán, nhập hàng, trả nhà cung cấp, thu nợ, trả hàng, chi vặt, kết toán gửi kèm `Idempotency-Key`; gửi lại cùng khóa thì nhận kết quả cũ. |
| Làm tròn | Đơn giá từ 100.000đ đến 1.000đ gần nhất, thấp hơn thì 100đ; tổng đơn đến 1.000đ gần nhất. Phần chênh lưu riêng và in dòng "Làm tròn". |
| Chống gian lận | Ghi mọi thao tác giỏ hàng, không tắt app khi còn đơn, "Bản in lại", kết toán đếm mù, đánh dấu ca lệch tiền/xóa nhiều/trả hàng ngay sau bán. |
| Cài đặt | Cửa hàng và sao lưu nằm trong CSDL; máy in là cài đặt riêng của từng máy (`settings.json`). |
| Đọc dữ liệu | Danh sách và báo cáo cộng tiền ngay trong SQL Server (`InvoiceSql`, `ReportReadService`), làm tròn giống Domain; index chép kèm cột cần đọc. Trả lời đi ra ngoài cửa hàng thì nén. |
| Mediator | Tự viết bộ dispatcher nhẹ (không phụ thuộc thư viện thương mại). |
| Log | Serilog, mỗi ngày một tệp: máy chủ ở `%PROGRAMDATA%\HardwareHub\logs`, app ở `%LOCALAPPDATA%\HardwareHub\logs`. Đặt khóa `LogHub` thì gửi thêm sang LogHub. |
| In hóa đơn | Hóa đơn A5/K80, phiếu kết toán, sao kê xuất PDF (QuestPDF) rồi in. |
| Triển khai | Máy chủ cài thành dịch vụ Windows bằng `deploy/install-api.ps1`. App WinUI 3 unpackaged, kèm sẵn Windows App SDK, máy cần có .NET 10 Runtime; chưa có script cài app. Yêu cầu Windows 10 1809+ hoặc Windows 11. |

## 6. Kiểm thử

- `HardwareHub.Domain.Tests`: quy đổi đơn vị, làm tròn, chọn giá, giá vốn bình quân, bán âm kho, FIFO công nợ, hạn mức nợ, chốt ca.
- `HardwareHub.Architecture.Tests`: Domain không phụ thuộc lớp nào; Application không phụ thuộc EF Core/Infrastructure/UI;
  module Bán hàng không tham chiếu Kho/Công nợ/Quỹ; entity không có setter public; app ở quầy chỉ biết Contracts và Printing.
- `HardwareHub.IntegrationTests`: chạy use case thật và API thật (qua HTTP) trên SQL Server.
  Máy khác `Server=.` thì đặt `HARDWAREHUB_TEST_SERVER` và `HARDWAREHUB_TEST_BACKUP`.

Tài liệu đầy đủ (nghiệp vụ, yêu cầu, use case, sơ đồ, CSDL, API, cài đặt, hướng dẫn): [HardwareHub-tai-lieu-du-an.docx](HardwareHub-tai-lieu-du-an.docx). Hạn chế đã biết ở mục 13.3 của tài liệu đó.

## 7. Truy cập từ xa và bản sao báo cáo

```
Trình duyệt ──https──► Cloudflare Access (mã gửi qua email)
                          └─► Worker gateway ─┬─ trang tĩnh (web/out)
                                              ├─ /api/v1/*  ──VPC + Tunnel──► API ở cửa hàng (127.0.0.1:5180)
                                              └─ /api/copy/* ──► D1 (bản sao, chỉ email chủ)
API ở cửa hàng ──PUT kèm khóa──► Worker ingest ──► D1
```

| Vấn đề | Quyết định |
|---|---|
| Máy cửa hàng tắt | Cổng trả lỗi `shop_offline`, web chỉ đường sang trang `/copy/`. Trang này không cần đăng nhập HardwareHub vì lúc đó không có máy chủ để kiểm tra; Access đã xác nhận email. |
| Tin ai | Cổng tự kiểm chữ ký, ứng dụng và hạn của danh tính Access. Lỡ tắt Access thì cổng vẫn từ chối mọi yêu cầu. |
| Việc của quầy | Cổng luôn gắn `X-HardwareHub-Remote` và bỏ các đầu mục `X-` do người gọi đặt. Endpoint `.AtShopOnly()` từ chối yêu cầu có đầu mục đó. |
| Khi nào gửi bản sao | Mỗi 15 phút và ngay sau kết toán. `rowversion` của SQL Server cho biết có gì đổi; chỉ tính lại những tháng có hóa đơn hoặc phiếu trả vừa ghi. |
| Gửi lại, gửi thiếu | Mỗi phần là một dòng JSON, bản mới thay bản cũ. Danh sách phần gửi sau cùng; cloud thấy thiếu thì trả 409 và cửa hàng gửi lại toàn bộ. |
| Hai Worker | Cổng bị chặn theo email còn máy cửa hàng không có email, nên nơi nhận tách riêng và dùng khóa ngẫu nhiên 256 bit. |
