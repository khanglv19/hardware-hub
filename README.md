# QLCH – Quản lý cửa hàng sắt thép & điện nước

Ứng dụng desktop **WinUI 3 (.NET 10)** + **SQL Server**, chạy offline trên máy tại quầy: bán hàng, kho, công nợ, quỹ ca, báo cáo.

Kiến trúc: **Modular Monolith + Layered + Event-Driven (trong tiến trình) + CQRS nhẹ**. Chi tiết: [docs/architecture.md](docs/architecture.md).

## Yêu cầu

- Windows 10 1809+ hoặc Windows 11, .NET SDK 10+
- SQL Server (Express/Developer) chạy ở máy cục bộ (`Server=.`); đổi trong `src/QLCH.App/appsettings.json` nếu khác

## Chạy

```powershell
dotnet tool restore
dotnet build QLCH.slnx
dotnet test QLCH.slnx
dotnet run --project src/QLCH.App
```

Lần chạy đầu, app tự tạo CSDL `QLCH` (migration) và hỏi tạo tài khoản chủ cửa hàng.

## Tạo migration mới

```powershell
dotnet ef migrations add <Ten> -p src/QLCH.Infrastructure -s src/QLCH.Infrastructure -o Persistence/Migrations
```
