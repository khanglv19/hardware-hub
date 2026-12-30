# HardwareHub: ghi chú cho người (và Claude) phát triển tiếp

Đọc trước: `docs/HardwareHub-tai-lieu-du-an.docx` (nghiệp vụ, 46 quy tắc BR, 33 use case, sơ đồ, 38 bảng CSDL, 113 endpoint; mục 13 là chỗ sửa từng việc và hạn chế đã biết), `docs/architecture.md`, `docs/PROGRESS.md`.
Trao đổi với chủ dự án bằng tiếng Việt đơn giản.

## Lệnh

- Chạy: `dotnet run --project src/HardwareHub.Api` rồi `dotnet run --project src/HardwareHub.App` (app cần API ở `127.0.0.1:5180`)
- Web quản trị: `cd web && npm install && npm run build` trước khi build API (API chép `web/out` vào `wwwroot`, mở ở `127.0.0.1:5180`); sửa web thì `npm run dev`; kiểm tra: `npm run lint`; kịch bản trình duyệt: `npm run e2e` với API mở trên CSDL thử trống (đọc `web/AGENTS.md`: Next.js 16 khác bản cũ)
- Build: `dotnet build HardwareHub.slnx -p:Platform=x64`
- Test: `dotnet test HardwareHub.slnx -p:Platform=x64` (integration test cần SQL Server tại `Server=.`)
- Migration: `dotnet ef migrations add <Ten> -p src/HardwareHub.Infrastructure -s src/HardwareHub.Infrastructure -o Persistence/Migrations` (API tự áp dụng khi mở; app không chạm CSDL)
- Chạy thử không đụng dữ liệu thật: đặt biến môi trường `ConnectionStrings__HardwareHub` trỏ tới CSDL tạm (vd `HardwareHub_UiCheck`) cho API và mở ở cổng khác (`--urls http://127.0.0.1:5181`); app đặt `Api__BaseUrl` trỏ tới cổng đó. Xong thì xóa CSDL tạm. `HardwareHub.exe --smoke` từ chối chạy với cổng 5180.

- Tài liệu Word: nội dung ở `docs/docgen/parts/*.ts`, bảng CSDL ở `tables.ts`, endpoint ở `api.ts`, sơ đồ ở `diagrams/*.puml`; rồi `cd docs/docgen && npm install && npm run build`.
  Thiếu bảng, cột, endpoint hay hình thì build báo lỗi. Đổi sơ đồ: `npm run diagrams` (cần Java); chụp lại web: `npm run shots`; số trang mục lục: `npm run toc` (cần LibreOffice, pdftotext). Sửa tính năng thì sửa luôn ở đó.
- Cloudflare: `cd cloud && npm run check && npm test`; mở web như từ xa: `npm run local` (đọc đầu tệp `cloud/test/run-local.mts`); kịch bản từ xa: `cd web && npm run e2e:remote`; đưa lên thật: `deploy/setup-cloud.ps1` (xem `docs/truy-cap-tu-xa.md`)

## Quy ước

- Clean architecture: Domain không phụ thuộc gì; Application không biết EF Core/WinUI (test kiến trúc sẽ đỏ nếu sai).
- Ghi dữ liệu qua command (pipeline log → quyền → kiểm tra → transaction → nhật ký); đọc qua query + read service.
- App chỉ có việc ở quầy (bán hàng, khách trả hàng, thu nợ, chi vặt, kết toán, tra cứu hàng, đổi mật khẩu, máy in) và chỉ gọi `HardwareHubClient`, không tham chiếu Infrastructure hay CSDL (test kiến trúc giữ). Việc quản trị thêm vào web, không thêm vào app.
  Endpoint đọc dữ liệu phải khai báo quyền bằng `.Require(...)` vì query không tự kiểm tra quyền. Endpoint ghi thì quyền ở `.Require(...)` phải khớp `RequiredPermission` của command.
- Web chỉ gọi API qua `web/src/lib/api.ts`: phiên nằm trong cookie HttpOnly, yêu cầu phải kèm header `X-HardwareHub-Web`. Web là trang tĩnh, không dùng tính năng cần máy chủ Next.js.
- Web chỉ viết TypeScript. Form trên web báo sửa dở qua `web/src/lib/unsaved.ts`.
- Giao diện web: kính trắng mờ (`.glass`, `.glass-menu`, `.sheet` trong `globals.css`) chỉ cho khung và menu; bảng, ô nhập gần như đặc để dễ đọc. Nền trang là màu chuyển nhẹ, không dùng hình (chủ dự án đã bỏ hình nền). Màu lấy từ `@theme`, không viết mã màu trong trang.
  Bảng dùng `DataTable`, ngày dùng `DateInput`, tiền 0đ trong bảng dùng `moneyOrDash`, nút lưu của form dài nằm trong `ActionBar`.
- Giao diện app: màu nhấn (đặt trong `App.xaml`, trùng web) chỉ dành cho nút chính của màn hình. Menu trái luôn có chữ dưới biểu tượng.
- Thanh trạng thái của app (`Controls/StatusBar`) nằm trong `MainWindow` nên có ở mọi màn hình: không đưa doanh thu hay tiền trong két vào đó (đếm mù).
- Màn hình Tra cứu ở quầy đọc `products/lookup` và `products/{id}/info`: hai chỗ này không bao giờ trả giá vốn hay giá của nhóm khách khác.
- Tiền chi hoặc hoàn trên web phải chọn nguồn (`MoneySource`): chỉ tiền lấy từ két của ca đang mở mới tính vào kết toán.
- App không bao giờ gửi giá hay giảm giá; máy chủ tính giá (`OrderPricer`). Mọi thao tác giỏ hàng phải để lại `CounterAction`.
- Chi vặt ghi ở màn hình Kết toán của app (`ExpensePanel`), hủy bằng dòng ngược lại trong sổ quỹ (`Shift.CancelExpense`). Bàn phím số dùng chung `Controls/NumberPad`.
- Trước khi kết toán xong, API không trả tiền lý thuyết hay doanh thu cho thu ngân (đếm mù).
- Yêu cầu ghi tiền phải có `Idempotency-Key`; ở app dùng `RetryKey`.
- Danh sách, báo cáo: cộng tiền trong SQL (`InvoiceSql`, `ReportReadService`), làm tròn từng dòng trước khi cộng như Domain (`ReportTests` canh). Không tải cả đối tượng về rồi mới cộng.
- Phản ứng giữa module (kho, công nợ, quỹ) bằng domain event handler, không gọi chéo module.
- Hóa đơn, phiếu in vẽ trong `HardwareHub.Printing` (API và app dùng chung), nhận `StoreOptions` làm tham số.
- Yêu cầu từ xa có đầu mục `X-HardwareHub-Remote` do cổng gắn. Việc của quầy phải khai báo `.AtShopOnly()`.
- Bản sao báo cáo (`ReportCopyBuilder`): không đưa số điện thoại, tài khoản, mật khẩu lên cloud. Mỗi phần thay trọn phần cũ.
- `cloud/` có hai Worker: `gateway` (sau Cloudflare Access) và `ingest` (nhận bản sao bằng khóa). Mã thật nằm trong `*.deploy.jsonc`, `setup.local.json`, không commit.
- Không xóa chứng từ, chỉ hủy kèm lý do. Sổ kho chỉ ghi thêm.
- Enum lưu theo số: chỉ thêm giá trị mới ở cuối, không đánh số lại. `Permission` bit 2, 12, 18, 20, `SalesInvoiceStatus` 2 và `ShiftStatus` 3 đã bỏ, không dùng lại.
- `TreatWarningsAsErrors` đang bật. Với `IReadOnlyList` trong code WinUI dùng `new T[] { }` thay cho collection expression (lỗi CsWinRT1032).
- Màn hình có form: override `FormState`/`UnfinishedWork` trong ViewModel để chặn đăng xuất khi đang nhập dở.
- Hóa đơn đánh số `yyyyMMdd.NNNN` theo ngày; chứng từ khác `PN-2026-0001`...
- Đã bỏ hẳn Báo giá và Giao hàng (theo yêu cầu chủ dự án), đừng thêm lại nếu không được yêu cầu.
