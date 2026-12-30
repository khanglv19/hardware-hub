# HardwareHub

**Plumbing, Electrical & Hardware Supply Management System**
*Hệ thống Quản lý Vật tư Điện nước & Kim khí*

App tính tiền **WinUI 3** → máy chủ **ASP.NET Core (.NET 10)** → **SQL Server**, chạy offline trên máy tại quầy: bán hàng, kho, công nợ, quỹ ca, báo cáo.
App ở quầy chỉ có việc của thu ngân: bán hàng, khách trả hàng, thu nợ, ghi chi vặt, kết toán, tra cứu hàng, đổi mật khẩu và chọn máy in.
Mọi việc quản trị nằm trên web **Next.js + TypeScript**: báo cáo, hóa đơn, hàng và giá, khuyến mãi, nhập hàng, kiểm kho, công nợ, Excel, người dùng, nhật ký, sao lưu, cài đặt.

Tài liệu đầy đủ, từ nghiệp vụ, use case, sơ đồ tới cài đặt và hướng dẫn: [docs/HardwareHub-tai-lieu-du-an.docx](docs/HardwareHub-tai-lieu-du-an.docx).

Kiến trúc: **Client–Server 3 tầng, Modular Monolith + Layered + Event-Driven (trong tiến trình) + CQRS nhẹ**. Chi tiết: [docs/architecture.md](docs/architecture.md).

## Yêu cầu

- Windows 10 1809+ hoặc Windows 11, .NET SDK 10+
- Node.js 22.18+ để build web quản trị
- SQL Server (Express/Developer) chạy ở máy cục bộ (`Server=.`); đổi trong `appsettings.json` của `HardwareHub.Api` nếu khác. App không nối vào SQL Server, chỉ cần địa chỉ máy chủ (`Api:BaseUrl`)

## Chạy

```powershell
dotnet tool restore
cd web; npm install; npm run build; cd ..   # web quản trị, build trước máy chủ
dotnet build HardwareHub.slnx
dotnet test HardwareHub.slnx
dotnet run --project src/HardwareHub.Api     # cửa sổ 1: máy chủ
dotnet run --project src/HardwareHub.App     # cửa sổ 2: app tính tiền
```

Web quản trị mở ở http://127.0.0.1:5180, đăng nhập bằng cùng tài khoản với app. Sửa web thì chạy `npm run dev` trong thư mục `web` (cần máy chủ đang chạy).

Dùng hằng ngày thì cài máy chủ thành dịch vụ Windows, tự chạy khi mở máy (PowerShell mở bằng quyền quản trị):

```powershell
.\deploy\install-api.ps1               # cài hoặc cập nhật
.\deploy\install-api.ps1 -Uninstall    # gỡ, dữ liệu giữ nguyên
```

Mở web ra ngoài cửa hàng (miễn phí, qua Cloudflare): [docs/truy-cap-tu-xa.md](docs/truy-cap-tu-xa.md).

Lần chạy đầu, máy chủ tự tạo CSDL `HardwareHub` (migration) và hỏi tạo tài khoản chủ cửa hàng.

Muốn dùng thử: trên web vào **Nhập, xuất Excel → Thêm dữ liệu mẫu** để thêm 81 mặt hàng (11 nhóm, kèm bảng giá 4 nhóm khách và tồn đầu kỳ) và 11 nhà cung cấp.
Mã hàng 6 số = đầu mã nhóm 2 số + số thứ tự 4 số (nhóm 10 Thép xây dựng → 100001); thêm hàng mới để trống mã thì phần mềm tự cấp theo nhóm.

Mật khẩu băm bằng Argon2id (64 MiB, 3 vòng, 4 luồng). Tài khoản còn mã băm PBKDF2 cũ được băm lại bằng Argon2id ở lần đăng nhập đúng tiếp theo.

## Tạo migration mới

```powershell
dotnet ef migrations add <Ten> -p src/HardwareHub.Infrastructure -s src/HardwareHub.Infrastructure -o Persistence/Migrations
```

## Sao lưu và khôi phục

Phần mềm tự sao lưu CSDL ra `C:\HardwareHub\Backup` (mặc định 24 giờ một lần, giữ 30 ngày, đổi được trên web, trang **Cài đặt**; trang **Sao lưu** để xem các bản và sao lưu ngay).
Thư mục này phải để ở chỗ dịch vụ SQL Server ghi được; nên chép thêm các file `.bak` ra USB hoặc Google Drive.

Khôi phục (đóng app và dừng máy chủ trước):

```powershell
sqlcmd -S . -E -C -Q "ALTER DATABASE [HardwareHub] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; RESTORE DATABASE [HardwareHub] FROM DISK = N'C:\HardwareHub\Backup\HardwareHub_20261217_110000.bak' WITH REPLACE; ALTER DATABASE [HardwareHub] SET MULTI_USER;"
```

## Cài đặt người dùng

Cài đặt cửa hàng và sao lưu sửa trên web, lưu trong cơ sở dữ liệu. Máy in và khổ giấy là của từng máy, chọn trong app, lưu ở `%LOCALAPPDATA%\HardwareHub\settings.json`.
Nhật ký thao tác (ai làm gì, lúc nào) nằm trong bảng `system.AuditLog`, xem trên web ở trang **Nhật ký thao tác**; log kỹ thuật của app ở `%LOCALAPPDATA%\HardwareHub\logs`, của máy chủ ở `%PROGRAMDATA%\HardwareHub\logs`.
