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
