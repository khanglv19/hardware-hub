# Kiến trúc phần mềm HardwareHub

*Plumbing, Electrical & Hardware Supply Management System · Hệ thống Quản lý Vật tư Điện nước & Kim khí*

Phần mềm quản lý cửa hàng sắt thép & điện nước: **một ứng dụng desktop duy nhất** (WinUI 3) chạy trên máy tính tại quầy,
vừa là máy bán hàng (POS) vừa xem báo cáo, dữ liệu nằm trên SQL Server cài cùng máy (chạy được khi mất mạng).

## 1. Kiểu kiến trúc

| Kiểu kiến trúc | Áp dụng thế nào | Vì sao |
|---|---|---|
| **Monolithic (Modular Monolith)** | Một tiến trình, một CSDL, một lần cài đặt. Bên trong chia thành các **module nghiệp vụ** có ranh giới rõ: Hàng hóa, Giá, Khách/NCC, Bán hàng, Nhập hàng, Kho, Công nợ, Quỹ ca, Người dùng. | Cửa hàng có một máy, vài người dùng. Microservices chỉ thêm chi phí vận hành. Chia module giúp sau này tách ra được nếu cần. |
| **Layered (N-tier)** | 4 lớp: Presentation → Application → Domain, Infrastructure cài đặt các interface của Application. Phụ thuộc chỉ đi vào trong (Domain không biết EF Core hay WinUI). | Nghiệp vụ (quy đổi đơn vị, giá vốn, công nợ) độc lập với giao diện và CSDL, test được không cần SQL Server. |
| **Event-Driven (trong tiến trình)** | Module phát **domain event** (`SaleCompleted`, `GoodsReceived`, `DebtPaymentRecorded`...). Module khác đăng ký xử lý: Kho trừ tồn, Công nợ ghi nợ, Quỹ ghi tiền vào ca. Tất cả chạy trong **cùng một transaction**. | Bán hàng không cần biết Kho hay Công nợ tồn tại. Thêm phản ứng mới (ví dụ gửi Zalo) chỉ cần thêm handler. |
| **CQRS (nhẹ)** | Ghi qua **command** (đi qua pipeline: log → phân quyền → kiểm tra dữ liệu → transaction). Đọc qua **query** dùng truy vấn tối ưu riêng, trả DTO. | Màn hình tìm hàng/báo cáo cần nhanh; thao tác ghi cần an toàn và có nhật ký. |

Không dùng: Client–Server/Web API, Microservices, SOA (không cần ở quy mô một máy). Phần gửi log sang hệ thống log tập trung
(C# + MongoDB) sẽ là một **sink Serilog**, không thay đổi kiến trúc.

## 2. Các lớp và project

```
src/
  HardwareHub.Domain          Lõi nghiệp vụ: aggregate, value object, domain event, domain service. Không phụ thuộc gì.
  HardwareHub.Application     Use case (command/query + handler), interface repository/dịch vụ, pipeline behavior,
                       handler cho domain event (phản ứng giữa các module).
  HardwareHub.Infrastructure  EF Core + SQL Server, repository, unit of work, cấp số chứng từ, đọc dữ liệu (read service),
                       băm mật khẩu, giờ Việt Nam.
  HardwareHub.App             WinUI 3 (MVVM, CommunityToolkit.Mvvm), Generic Host + DI, Serilog. Composition root.
tests/
  HardwareHub.Domain.Tests        Unit test cho quy tắc nghiệp vụ.
  HardwareHub.Architecture.Tests  Test kiến trúc (NetArchTest): build đỏ nếu lớp phụ thuộc sai chiều.
```

```
 ┌──────────────── HardwareHub.App (WinUI 3) ────────────────┐
 │  View (XAML) ── x:Bind ──► ViewModel ──► IUseCases  │
 └──────────────────────────────┬─────────────────────┘
                                ▼ command / query
 ┌──────────────── HardwareHub.Application ──────────────────┐
 │  Pipeline: Log → Phân quyền → Kiểm tra → Transaction│
 │  Handler use case  ·  Domain event handler          │
 │  Interface: IRepository, IUnitOfWork, IReadService  │
 └───────────────┬───────────────────────▲────────────┘
                 ▼                       │ cài đặt
 ┌──────── HardwareHub.Domain ───────┐  ┌───── HardwareHub.Infrastructure ─────┐
 │ Aggregate, Value Object,   │  │ EF Core, SQL Server,          │
 │ Domain Event, quy tắc      │◄─│ repository, read service      │
 └────────────────────────────┘  └───────────────────────────────┘
```

## 3. Mô hình nghiệp vụ (Domain)

- **Value object**: `Money` (VND, số nguyên đồng), `Quantity` (3 chữ số thập phân).
- **Aggregate** chỉ sửa được qua phương thức, tự bảo vệ quy tắc:
  - `Product`: đơn vị gốc + đơn vị quy đổi (1 cây phi 10 = 7,21 kg), nhiều mã vạch, khóa tìm kiếm không dấu.
  - `PriceEntry`: giá theo nhóm (Lẻ/Thợ/Nhà thầu/Đại lý) hoặc giá riêng của khách, có ngày hiệu lực. Không sửa, chỉ thêm → chính là lịch sử giá.
  - `SalesInvoice`: Nháp ⇄ Giữ tạm → Hoàn tất → Hủy. Dòng hóa đơn lưu bản chụp tên, đơn vị, hệ số, giá. Không sửa sau khi chốt.
  - `PurchaseReceipt`: phân bổ phí vận chuyển theo giá trị, cân thực tế vs barem.
  - `StockItem` + `StockMovement`: tồn kho theo đơn vị gốc, giá vốn **bình quân gia quyền**; sổ kho chỉ ghi thêm.
  - `DebtItem` + `DebtPayment`: khoản nợ mở theo chứng từ, thu nợ phân bổ **FIFO** (hoặc chọn tay), xóa nợ lẻ có lý do.
  - `Shift`: quỹ ca, tiền mặt lý thuyết = dự phòng đầu ca + thu − chi. Đăng nhập là tự mở ca với tiền dự phòng; kết toán lưu số tờ từng mệnh giá, chênh lệch in trên phiếu kết toán.
  - `User`: nhiều vai trò, bảng quyền theo tài liệu nghiệp vụ.
- **Domain service**: `PriceResolver` (giá riêng → giá nhóm → giá lẻ), `PriceAdjustment` (đổi giá thép hàng loạt), `FifoAllocator`.

**Quy tắc chung**: không xóa chứng từ (chỉ hủy kèm lý do); mọi số dư (tồn kho, công nợ, quỹ) tính lại được từ chứng từ/sổ cái.

## 4. Luồng một lần bán hàng

```
ViewModel ──CheckoutSaleCommand──► Dispatcher
  └─ LoggingBehavior → AuthorizationBehavior → ValidationBehavior → TransactionBehavior (BEGIN TRAN)
       └─ CheckoutSaleHandler
            ├─ lấy khách, ca đang mở, giá hiệu lực (read service)
            ├─ SalesInvoice.AddLine / ApplyDiscount / RoundTotalDown
            ├─ kiểm tra ngưỡng giảm giá, hạn mức nợ (chủ duyệt bằng tài khoản nếu vượt)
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
| Đồng thời | `rowversion` trên mọi aggregate (khóa lạc quan). |
| Số chứng từ | `HD-2026-0001`, cấp bằng `UPDATE ... OUTPUT` trong transaction: không trùng, không nhảy số khi rollback. |
| DbContext | Mỗi thao tác một DI scope → một DbContext ngắn hạn. |
| Mediator | Tự viết bộ dispatcher nhẹ (không phụ thuộc thư viện thương mại). |
| Log | Serilog, file theo ngày tại `%LOCALAPPDATA%\HardwareHub\logs`; sau này thêm sink sang hệ thống log tập trung. |
| In hóa đơn | Hóa đơn A5/K80, phiếu kết toán, sao kê xuất PDF (QuestPDF) rồi in. |
| Triển khai | WinUI 3 unpackaged + self-contained: chép thư mục là chạy. Yêu cầu Windows 10 1809+ hoặc Windows 11. |

## 6. Kiểm thử

- `HardwareHub.Domain.Tests`: quy đổi đơn vị, làm tròn, chọn giá, giá vốn bình quân, bán âm kho, FIFO công nợ, hạn mức nợ, chốt ca.
- `HardwareHub.Architecture.Tests`: Domain không phụ thuộc lớp nào; Application không phụ thuộc EF Core/Infrastructure/UI;
  module Bán hàng không tham chiếu Kho/Công nợ/Quỹ; entity không có setter public.
- `HardwareHub.IntegrationTests`: chạy use case thật trên SQL Server.

Tài liệu đầy đủ (nghiệp vụ, chức năng, CSDL): [HardwareHub-tai-lieu-du-an.docx](HardwareHub-tai-lieu-du-an.docx).

## 7. Lộ trình

- **P1** (đang làm): hàng hóa, bảng giá, bán lẻ/bán nợ, in hóa đơn, nhập hàng, kho, khách/NCC, công nợ, ca, phân quyền, nhập Excel, sao lưu.
- **P2**: kiểm kho, trả hàng, khuyến mãi, báo cáo lãi gộp/tuổi nợ (đã xong; báo giá và giao hàng đã bỏ theo yêu cầu).
- **P3**: Zalo, VietQR, hóa đơn điện tử, cân điện tử, gửi log tập trung.
