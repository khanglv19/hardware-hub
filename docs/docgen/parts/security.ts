import { bullets, h1, h2, note, table, type Block } from "../lib.ts";

export const security = (): Block[] => [
  h1("11. Bảo mật"),
  h2("11.1. Các lớp bảo vệ"),
  ...table(["Lớp", "Cách làm", "Chặn điều gì"], [
    ["Mạng", "API chỉ nghe ở `127.0.0.1`. Từ xa đi qua Tunnel do máy cửa hàng tự nối ra", "Người trong mạng LAN hoặc trên Internet gọi thẳng vào API, SQL Server"],
    ["Cloudflare Access", "Chỉ email trong danh sách nhận được mã. Cổng tự kiểm lại chữ ký, thời hạn và đúng ứng dụng", "Người lạ, và cả trường hợp lỡ tắt Access"],
    ["Mật khẩu", "Argon2id (64 MiB, 3 vòng, 4 luồng), muối riêng từng người", "Dò ngược mật khẩu khi lộ cơ sở dữ liệu"],
    ["Đăng nhập", "Sai 5 lần khóa 15 phút, thông báo không nói sai tên hay sai mật khẩu", "Dò mật khẩu"],
    ["Phiên", "Token ngẫu nhiên 256 bit, cơ sở dữ liệu chỉ giữ mã băm, hết hạn sau 24 giờ", "Lấy được cơ sở dữ liệu cũng không giả được phiên"],
    ["Web", "Cookie HttpOnly, SameSite=Strict, bắt buộc đầu mục riêng, có Content-Security-Policy", "Trang lạ gọi thay (CSRF), mã độc đọc phiên (XSS), nhúng trang"],
    ["Quyền", "Kiểm tra ở máy chủ cho từng yêu cầu, menu chỉ là phần nhìn thấy", "Gọi thẳng API để làm việc không được phép"],
    ["Việc của quầy", "Từ chối khi yêu cầu đến từ xa", "Bán hàng, lấy tiền trong két từ bên ngoài"],
    ["Dịch vụ Windows", "Tài khoản ảo riêng, chỉ có quyền trên cơ sở dữ liệu HardwareHub và thư mục sao lưu", "Lỗi của máy chủ lan ra cả máy"],
    ["Nhật ký", "Che mật khẩu, không có nút sửa hay xóa", "Lộ mật khẩu qua log, xóa dấu vết"],
    ["Bản sao trên cloud", "Không có số điện thoại, tài khoản, mật khẩu. Nơi nhận tách riêng, cần khóa", "Lộ thông tin khách, người lạ ghi đè báo cáo"],
  ], [0.9, 2.2, 1.7]),
  h2("11.2. Bí mật nằm ở đâu"),
  ...table(["Bí mật", "Nơi giữ", "Không được"], [
    ["Mật khẩu người dùng", "Mã băm trong `identity.Users`", "Ghi vào tài liệu, mã nguồn"],
    ["Khóa gửi bản sao, khóa LogHub", "Biến môi trường của dịch vụ", "Ghi vào `appsettings.json` rồi commit"],
    ["Token của Tunnel", "Dịch vụ `cloudflared`", "Gửi cho người khác"],
    ["Email chủ cửa hàng, khóa nhận", "Secret của Worker", "Ghi vào `wrangler.*.jsonc`"],
    ["Mã D1, mã dịch vụ VPC", "`cloud/setup.local.json`, `*.deploy.jsonc`, đã có trong `.gitignore`", "Commit"],
  ], [1.2, 1.9, 1.4]),
  h2("11.3. Rủi ro còn lại"),
  ...bullets([
    "**Người có quyền quản trị Windows trên máy cửa hàng làm được mọi thứ**, kể cả sửa thẳng cơ sở dữ liệu. Thu ngân nên dùng tài khoản Windows thường.",
    "Thư mục sao lưu mặc định nằm ở `C:\\HardwareHub\\Backup`; tài khoản Windows thường trên máy cũng sửa, xóa được tệp ở đó. Nên chép ra ngoài máy, hoặc bớt quyền của thư mục.",
    "Tệp sao lưu không mã hóa. Ai lấy được tệp thì đọc được tên và số điện thoại khách.",
    "App và API nói chuyện bằng HTTP không mã hóa, chấp nhận được vì cùng một máy. Nếu sau này đặt quầy ở máy khác thì phải thêm HTTPS.",
    "Cloudflare thấy được nội dung đi qua cổng, vì họ là nơi kết thúc HTTPS.",
  ]),
  ...note("Mật khẩu quản trị của bản cũ từng nằm trong tài liệu và lịch sử git, nên phải đổi trước khi mở web ra ngoài."),
];
