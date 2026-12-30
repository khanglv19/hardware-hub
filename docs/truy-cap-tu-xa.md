# Mở web quản trị ra ngoài qua Cloudflare

Làm một lần trên máy cửa hàng, khoảng 20 phút. Dùng gói miễn phí, không cần tên miền, không mở cổng trên router.

Xong thì có hai cách xem từ xa, cùng một địa chỉ `https://hardwarehub.<tên>.workers.dev`:

- Máy cửa hàng bật: dùng đủ web quản trị như ngồi tại cửa hàng.
- Máy cửa hàng tắt hoặc rớt mạng: chủ cửa hàng xem bản sao báo cáo gửi lên lần cuối.

## Chuẩn bị

1. Máy chủ đã cài bằng `.\deploy\install-api.ps1`, máy có Node.js 22.18 trở lên.
2. **Đổi mật khẩu quản trị.** Mật khẩu từng ghi trong tài liệu không được dùng khi web mở ra ngoài.
3. Tài khoản tại https://dash.cloudflare.com/sign-up.
4. Bật **Zero Trust** trong trang Cloudflare, đặt tên nhóm, chọn gói **Free**. Cloudflare vẫn hỏi thẻ ở bước này nhưng ghi rõ gói Free không bị trừ tiền.
5. Mở mục **Workers & Pages** một lần để Cloudflare cấp địa chỉ `<tên>.workers.dev`.

## Cài đặt

Tên nút trên trang Cloudflare có thể đổi theo thời gian.

1. Mở PowerShell **bằng quyền quản trị**, vào thư mục dự án.
2. Trong trang Cloudflare, mở **Workers VPC → Tunnels → Create tunnel**, đặt tên `hardwarehub-shop`.
3. Chọn Windows, chép dòng lệnh có token (đoạn dài bắt đầu bằng `eyJ`). Không chạy dòng đó, chỉ cần dán vào script. Token là bí mật, đừng gửi cho ai.
4. Chạy `.\deploy\setup-cloud.ps1 -OwnerEmails 'email-cua-chu@gmail.com'`. Trình duyệt mở ra để cho phép đăng nhập Cloudflare; dán token khi được hỏi.
5. Script dừng lại chờ bật lớp chặn email. Trong trang Cloudflare:
   - **Workers & Pages → hardwarehub → Access**, chọn bảo vệ toàn bộ (**All traffic**), chỉ cho các email được phép. Cách đăng nhập để **One-time PIN**.
   - **Zero Trust → Access controls → Applications**, mở ứng dụng vừa tạo, chép **Application Audience (AUD) Tag** ở phần Additional settings.
   - Team domain xem ở **Zero Trust → Settings**, dạng `ten.cloudflareaccess.com`.
   - Dán hai giá trị đó vào script.
6. Không bật chặn email cho Worker `hardwarehub-ingest`: đó là nơi máy cửa hàng gửi báo cáo, có khóa riêng.
7. Tắt chế độ Sleep của máy.

Chạy lại script bao nhiêu lần cũng được, ví dụ sau khi cập nhật mã nguồn hoặc đổi danh sách email.

## Kiểm tra

1. Mở địa chỉ web bằng điện thoại dùng 4G: phải hỏi email, gửi mã về email, rồi mới tới màn đăng nhập HardwareHub.
2. Thử một email không có trong danh sách: không nhận được mã.
3. Trên web, mở **Sao lưu**, phần "Bản sao báo cáo trên cloud" phải ghi giờ gửi lần cuối.
4. Tắt máy cửa hàng rồi mở lại web: hiện "Máy cửa hàng đang tắt hoặc mất mạng" và nút xem bản sao.

## Bảo vệ những gì

| Lớp | Làm gì |
|---|---|
| Cloudflare Access | Chỉ email trong danh sách mới tới được web. Cổng tự kiểm lại chữ ký của Access, thiếu là từ chối. |
| Tài khoản HardwareHub | Kiểm tra quyền ở mọi yêu cầu. Sai mật khẩu 5 lần khóa 15 phút. |
| Chỉ làm tại cửa hàng | Bán hàng, thu nợ, khách trả hàng, chi vặt, kết toán và tạo tài khoản chủ lần đầu không làm được từ xa. |
| Bản sao báo cáo | Chỉ email chủ xem được. Không có số điện thoại, tài khoản hay mật khẩu. |

## Tắt đi

`.\deploy\setup-cloud.ps1 -Uninstall` ngắt máy khỏi Cloudflare. Bản sao đã gửi vẫn còn trên cloud cho tới khi xóa CSDL D1 `hardwarehub-reports`.

Workers VPC đang trong giai đoạn thử nghiệm và miễn phí. Nếu Cloudflare thu tiền thì chạy lệnh trên để ngừng dùng.

## Thử trên máy lập trình, không cần tài khoản

```powershell
cd web; npm install; npm run build; cd ..   # cổng cần trang web đã đóng gói
cd cloud; npm install
npm run check; npm test     # kiểm tra kiểu và 6 kịch bản của cổng
npm run local               # http://127.0.0.1:8787 đóng vai web từ xa
```

`npm run local` in ra hai giá trị `ReportCopy__Url` và `ReportCopy__Key` cần đặt cho API để thử gửi bản sao.
