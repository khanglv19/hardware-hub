# HardwareHub

**Plumbing, Electrical & Hardware Supply Management System**
*Hệ thống Quản lý Vật tư Điện nước & Kim khí*

Ứng dụng desktop **WinUI 3 (.NET 10)** + **SQL Server**, chạy offline trên máy tại quầy: bán hàng, kho, công nợ, quỹ ca, báo cáo.

Kiến trúc: **Modular Monolith + Layered + Event-Driven (trong tiến trình) + CQRS nhẹ**. Chi tiết: [docs/architecture.md](docs/architecture.md).

## Yêu cầu

- Windows 10 1809+ hoặc Windows 11, .NET SDK 10+
- SQL Server (Express/Developer) chạy ở máy cục bộ (`Server=.`); đổi trong `src/HardwareHub.App/appsettings.json` nếu khác

## Chạy

```powershell
dotnet tool restore
dotnet build HardwareHub.slnx
dotnet test HardwareHub.slnx
dotnet run --project src/HardwareHub.App
```

Lần chạy đầu, app tự tạo CSDL `HardwareHub` (migration) và hỏi tạo tài khoản chủ cửa hàng.

## Tạo migration mới

```powershell
dotnet ef migrations add <Ten> -p src/HardwareHub.Infrastructure -s src/HardwareHub.Infrastructure -o Persistence/Migrations
```

## Sao lưu và khôi phục

Phần mềm tự sao lưu CSDL ra `C:\HardwareHub\Backup` (mặc định 24 giờ một lần, giữ 30 ngày, đổi được trong **Cài đặt**).
Thư mục này phải để ở chỗ dịch vụ SQL Server ghi được; nên chép thêm các file `.bak` ra USB hoặc Google Drive.

Khôi phục (đóng phần mềm trước):

```powershell
sqlcmd -S . -E -C -Q "ALTER DATABASE [HardwareHub] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; RESTORE DATABASE [HardwareHub] FROM DISK = N'C:\HardwareHub\Backup\HardwareHub_20261217_110000.bak' WITH REPLACE; ALTER DATABASE [HardwareHub] SET MULTI_USER;"
```

## Cài đặt người dùng

Cài đặt sửa trong app (thông tin cửa hàng, máy in, sao lưu) lưu ở `%LOCALAPPDATA%\HardwareHub\settings.json` và đè lên `appsettings.json`.
Nhật ký thao tác (ai làm gì, lúc nào) nằm trong bảng `system.AuditLog`, xem ở **Cài đặt → Nhật ký thao tác**; log kỹ thuật ở `%LOCALAPPDATA%\HardwareHub\logs`.
