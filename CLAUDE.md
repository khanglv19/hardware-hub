# HardwareHub: ghi chú cho người (và Claude) phát triển tiếp

Đọc trước: `docs/HardwareHub-tai-lieu-du-an.docx` (nghiệp vụ, màn hình, kiến trúc, 32 bảng CSDL), `docs/architecture.md`, `docs/PROGRESS.md`.
Trao đổi với chủ dự án bằng tiếng Việt đơn giản.

## Lệnh

- Build: `dotnet build HardwareHub.slnx -p:Platform=x64`
- Test: `dotnet test HardwareHub.slnx -p:Platform=x64` (integration test cần SQL Server tại `Server=.`)
- Migration: `dotnet ef migrations add <Ten> -p src/HardwareHub.Infrastructure -s src/HardwareHub.Infrastructure -o Persistence/Migrations` (app tự áp dụng khi mở)
- Chạy thử không đụng dữ liệu thật: đặt biến môi trường `ConnectionStrings__HardwareHub` trỏ tới CSDL tạm (vd `HardwareHub_UiCheck`), xong thì xóa CSDL đó.

## Quy ước

- Clean architecture: Domain không phụ thuộc gì; Application không biết EF Core/WinUI (test kiến trúc sẽ đỏ nếu sai).
- Ghi dữ liệu qua command (pipeline log → quyền → kiểm tra → transaction → nhật ký); đọc qua query + read service.
- Phản ứng giữa module (kho, công nợ, quỹ) bằng domain event handler, không gọi chéo module.
- Không xóa chứng từ, chỉ hủy kèm lý do. Sổ kho chỉ ghi thêm.
- Enum lưu theo số: chỉ thêm giá trị mới ở cuối, không đánh số lại. `Permission` bit 18 và 20 đã bỏ, không dùng lại.
- `TreatWarningsAsErrors` đang bật. Với `IReadOnlyList` trong code WinUI dùng `new T[] { }` thay cho collection expression (lỗi CsWinRT1032).
- Màn hình có form: override `FormState`/`UnfinishedWork` trong ViewModel để chặn đăng xuất khi đang nhập dở.
- Hóa đơn đánh số `yyyyMMdd.NNNN` theo ngày; chứng từ khác `PN-2026-0001`...
- Đã bỏ hẳn Báo giá và Giao hàng (theo yêu cầu chủ dự án), đừng thêm lại nếu không được yêu cầu.
