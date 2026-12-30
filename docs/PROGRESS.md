# Tiến độ HardwareHub

Ghi chú để tiếp tục công việc giữa các phiên làm việc. Cập nhật mỗi khi xong một mốc.

## Đang làm: tách app tính tiền và web quản trị (từ 24/12/2026)

Thiết kế đã duyệt: https://claude.ai/artifact/7pPGtBQYy7wocSK8AytW1v. Đây là dự án mô phỏng, chi phí 0đ.

Giai đoạn 1, API và app tính tiền (đã gộp vào `main`, PR 1):
- `HardwareHub.Api` (dịch vụ Windows, `127.0.0.1:5180`) và `HardwareHub.Contracts` (client dùng chung). Script cài: `deploy/install-api.ps1`
- Giỏ hàng, đơn treo lưu ở máy chủ: mất điện hay tắt app đột ngột vẫn còn. Quét là hàng vào giỏ ngay (số lượng 1) và ghi nhật ký
- Thu ngân bán đúng giá hệ thống: bỏ sửa giá, giảm dòng, giảm đơn, "Bớt lẻ". Giá và tổng đơn tự làm tròn, mức làm tròn sửa trong Cài đặt
- Không tắt được app khi còn giỏ hàng hoặc đơn treo; hóa đơn in từ lần thứ hai có chữ "BẢN IN LẠI"; kết toán đếm mù
- Nhật ký tại quầy và ca cần xem lại: đã có API (`/counter-actions`, `/shift-reviews`), xem trên web
- Thêm nhanh khách ở quầy (tên, số điện thoại); hạn mức nợ do quản trị đặt. Mẫu quyền Thu ngân không còn màn hình Khách hàng
- Cài đặt cửa hàng và sao lưu chuyển vào CSDL (tự chép từ `settings.json` cũ một lần); tự sao lưu do máy chủ làm
- Sai mật khẩu 5 lần khóa 15 phút

Giai đoạn 2, web quản trị (`web/`, Next.js xuất trang tĩnh, API phục vụ luôn tại `http://127.0.0.1:5180`):
- Trang: tổng quan, doanh thu và lãi, tồn kho, tuổi nợ, hóa đơn (xem, PDF, hủy), khách trả hàng, hàng và giá bán, đổi giá hàng loạt,
  khuyến mãi, khách hàng, nhà cung cấp, các ca bán hàng (ca cần xem lại), nhật ký tại quầy, đổi mật khẩu
- Hủy hóa đơn trên web phải chọn tiền hoàn lấy từ két của ca đang mở hay nguồn khác; chỉ tiền từ két mới trừ vào kết toán
- Hóa đơn đã có hàng trả lại thì không hủy được nữa (trước đây hoàn tiền và nhập kho hai lần)
- Đổi giá hàng loạt: giá đã đổi sau lúc xem trước thì phải xem trước lại
- Menu chỉ hiện việc được cấp quyền, API vẫn kiểm tra quyền ở từng yêu cầu. Dùng được trên điện thoại
- Trang hàng và giá bán ghi rõ "Quầy bán ..." khi giá làm tròn khác giá đã đặt; báo cáo ghi rõ mặt hàng bán khi chưa có giá vốn
- Đã thử trên Windows 26/12/2026: build, 111 test, `--smoke`, kịch bản trình duyệt đều đạt. Next.js build trên Windows đặt sai tên tệp tải trước,
  `web/scripts/fix-windows-export.mts` sửa lại sau mỗi lần build
- Chưa thử: in ra máy in thật

Giai đoạn 3, phần quản trị còn lại lên web, app chỉ còn việc ở quầy:
- Trang mới: phiếu nhập hàng, trả nhà cung cấp, kiểm kho, công nợ khách, công nợ nhà cung cấp, nhập/xuất Excel (kèm nạp dữ liệu mẫu),
  người dùng và phân quyền, nhật ký thao tác, sao lưu, cài đặt cửa hàng
- App bỏ các màn hình đó cùng hóa đơn, hàng hóa, khuyến mãi, khách hàng, nhà cung cấp, báo cáo. Còn: bán hàng, khách trả hàng,
  tra cứu hàng, thu nợ, kết toán, cài đặt (máy in, đổi mật khẩu). App không còn nối vào SQL Server, không cập nhật CSDL
- Trả tiền nhập hàng, trả nhà cung cấp, nhận tiền nhà cung cấp hoàn lại phải chọn tiền từ két của ca đang mở hay nguồn khác
- Người được cấp quyền quản lý người dùng nhưng không phải admin thì không đặt lại được mật khẩu của người có quyền cao hơn mình
- PDF trên web in đúng tên cửa hàng đã đặt; sao kê ghi đúng "Trả hàng, trừ vào nợ"; nhật ký đăng nhập ghi tên người đăng nhập
- Cài đặt cũ trong `settings.json` không còn tự chép vào CSDL (bản giai đoạn 1 và 2 đã làm một lần)

Giai đoạn 4, truy cập từ xa (`cloud/`, `deploy/setup-cloud.ps1`, hướng dẫn ở `docs/truy-cap-tu-xa.md`):
- Cổng trên Cloudflare chỉ cho email được phép, chuyển yêu cầu về API qua tunnel; việc của quầy không làm được từ xa
- Máy cửa hàng gửi bản sao báo cáo mỗi 15 phút và sau kết toán; máy tắt thì chủ xem ở trang `/copy/`
- Trang Sao lưu hiện giờ gửi bản sao lần cuối, lỗi nếu có và nút "Gửi ngay"
- Đã thử trọn đường đi trên máy lập trình bằng bản chạy thử của Cloudflare (cổng, D1, tắt máy, bật lại). Chưa thử trên Cloudflare thật

- Đã thử trên Windows 26/12/2026: build, 124 test, 6 test cổng, 10 kịch bản web, 1 kịch bản từ xa đều đạt

Màn hình bán hàng, theo góp ý của chủ dự án 27/12/2026:
- Hàng vừa quét, nhập mã hoặc tìm theo tên nằm ở khung chờ; Enter lần nữa hoặc quét hàng khác thì mới lên danh sách.
  Máy chủ vẫn giữ và ghi nhật ký ngay lúc quét, nên bỏ hàng đang chờ cũng để lại dấu vết.
  Tiền hàng, làm tròn, tổng cộng chỉ tính hàng đã lên danh sách
- Danh sách đơn đang treo hiện mã đơn, chỉ lấy phần số phía sau (DQ20261227.0012 → 0012)
- Bỏ ô chọn đơn vị trong danh sách. Hàng nhiều đơn vị: quét mã vạch ra đúng đơn vị của mã đó, nhập mã 6 số ra đơn vị đầu tiên có giá

Giai đoạn 5, cài đặt và tài liệu:
- File Word viết lại theo bản tách app và web, tạo từ `docs/docgen` (sửa ở đó rồi `npm run build`); đã bỏ mật khẩu quản trị khỏi tài liệu
- `install-api.ps1`: `-BackupDir` giờ là thư mục sao lưu mặc định của máy chủ, cài lại với `-InstallDir` khác thì dịch vụ chạy đúng bản mới
- Chưa làm, cần chủ dự án vì phải có quyền quản trị Windows và tài khoản Cloudflare (`install-api.ps1` đã chạy được 27/12/2026): thử dịch vụ tự chạy lại
  khi mở máy, chạy `setup-cloud.ps1`, thử tắt máy với địa chỉ thật; in ra máy in thật

Rà soát toàn dự án 30/12/2026, lỗi đã sửa:
- Hai việc cùng lúc: phiếu chi hoặc tiền bán không lọt vào ca vừa đếm tiền xong, một thu ngân không mở được hai ca, một hóa đơn không vừa trả hàng
  vừa hủy. Hóa đơn, ca, phiếu kiểm kho được khóa theo từng chứng từ khi ghi (`ExclusiveRepository`); luôn khóa hóa đơn trước rồi mới tới ca
- Kết toán: bảng đếm tiền sai mệnh giá hoặc trùng mệnh giá thì báo lỗi rõ ràng. Trạng thái khuyến mãi theo ngày của cửa hàng
- App: xóa trống ô số ở màn trả hàng không còn làm tắt app; trả không hóa đơn đổi đơn vị thì đổi giá theo;
  thu nợ hoặc kết toán đã lưu mà in lỗi thì báo rõ là đã lưu
- Web: ô số lẻ gõ sai kiểu (như 1.234,5) thì báo, trước đây âm thầm hiểu là để trống hoặc 0
- Test lấy ngày theo giờ Việt Nam (`ShopTime`), chạy đúng cả sau nửa đêm trên máy ở múi giờ khác

Giao diện mới, theo yêu cầu của chủ dự án 30/12/2026:
- Web theo phong cách Glassmorphism: menu gom 6 nhóm, mỗi lúc mở một nhóm; Tổng quan có doanh thu lớn, "Cần để ý", bán chạy trong tháng;
  bảng dài giữ tiêu đề khi cuộn và hiện 50 dòng một lần; bấm cả dòng để mở; ngày luôn là ngày/tháng/năm; nút lưu ghim ở đáy form dài.
  Nền trang là màu chuyển nhẹ, không có hình; menu trái là kính trắng, cách đều ba mép; thanh cuộn mảnh.
  Máy tắt hiệu ứng trong suốt hoặc trình duyệt cũ thì khung chuyển sang nền đặc
- App, màn hình Tra cứu (trước là Tra cứu giá): tìm theo tên không dấu, tên gọi khác, mã hoặc mã vạch, lọc theo nhóm hàng, xem mã 6 số, giá từng đơn vị,
  khuyến mãi, tồn kho, quy cách, vị trí, mã vạch. Hàng ngừng bán vẫn tra được. Thu ngân không thấy giá vốn, máy chủ không gửi xuống.
  Nút "Toàn bộ hàng" sổ ra bảng mọi mặt hàng (mã, tên, nhóm, giá, tồn), chọn một món thì bảng thu lại để xem thông tin
- App, thanh trạng thái dưới cùng ở mọi màn hình (kể cả đăng nhập): tài khoản, máy chủ, máy in, pin (nếu máy có), Caps Lock (khi đang bật),
  ngày, giờ. Máy chủ mất kết nối, máy in hỏng hoặc pin yếu thì chữ đỏ kèm dấu cảnh báo. Không hiện doanh thu vì kết toán là đếm mù
- App mở toàn màn hình, che thanh taskbar; F11 (hoặc nút ở màn đăng nhập) để thu lại, nút "Thoát ứng dụng" ở màn đăng nhập
- App, màn đăng nhập: nút bật/tắt bàn phím trên màn hình; bàn phím ảo có thêm trang ký tự (!#$) để gõ được mọi mật khẩu
- App, các màn khác: menu trái có chữ dưới biểu tượng; màu nhấn trùng web và chỉ dành cho nút chính; Thu nợ có tiêu đề cột, lời nhắc chọn khách và
  vẫn hiện thông báo khi khách vừa trả hết nợ; thanh toán đủ tiền thì hết màu cảnh báo; Kết toán để tổng tiền ngay trên nút Lưu

Tài liệu dự án viết lại 30/12/2026 (`docs/HardwareHub-tai-lieu-du-an.docx`, nguồn ở `docs/docgen`):
- Có phân tích nghiệp vụ, 46 quy tắc (BR), 33 use case, 35 yêu cầu (FR) nối tới kiểm thử, 35 sơ đồ, 38 bảng, 113 endpoint, giao diện,
  cài đặt, hướng dẫn, bảo mật, kiểm thử, công thức sửa code. Lúc sinh tệp, từ điển dữ liệu và danh sách endpoint được đối chiếu với code
- Đối chiếu ra hai lỗi phân quyền, đã sửa: lập phiếu trả hàng và thêm công trình đòi thêm quyền Bán hàng dù đã có đúng quyền
- Hạn chế tìm được, chưa sửa (mục 13.3 của tài liệu): tiền khách trả dư không tự trừ vào nợ sau;
  giá riêng từng khách chưa có chỗ đặt; ca mới mở ngay sau kết toán; thư mục sao lưu ai dùng máy cũng xóa được; chưa có script cài app

Chi vặt và dọn code thừa, theo yêu cầu của chủ dự án 30/12/2026:
- App, màn hình Kết toán có nút "Chi vặt": nhập số tiền, chọn nhanh hoặc gõ nội dung, xem các khoản trong ca, hủy khoản ghi nhầm kèm lý do.
  Đang đếm tiền mà mở Chi vặt thì số tờ đã đếm vẫn còn
- Mỗi khoản có số CV-2026-0001. Hủy thì sổ quỹ thêm dòng ngược lại, dòng cũ giữ nguyên. Không cần duyệt
- Phiếu kết toán liệt kê từng khoản. Web, trang Các ca bán hàng có cột Chi vặt, bấm vào để xem từng khoản. Bản sao trên cloud chỉ có tổng
- Dọn code: hai bàn phím số giống nhau ở Bán hàng và Tra cứu gộp thành `Controls/NumberPad`; bỏ lệnh, trường, quyền, trạng thái không ai dùng ở
  app, web và máy chủ. Phần giữ lại có chủ ý ghi ở mục 13.3 của tài liệu
- Dọn CSDL (migration `RemoveUnusedColumns`): 38 bảng đều đang dùng, bỏ 6 cột không còn code nào ghi: `Users.MaxDiscountPercent`,
  `Shifts.ConfirmedBy`, `Shifts.VarianceNote`, `Categories.ParentId`, `CustomerProjects.IsClosed`, `PurchaseReceipts.Note`

Tải dữ liệu nhanh hơn, theo yêu cầu của chủ dự án 30/12/2026 (đo với dữ liệu giả cỡ 4 năm, bảng số ở mục 12.5 của tài liệu):
- Doanh thu 1 năm từ 15,9 giây còn 0,7 giây; Tổng quan 1,2 giây còn 0,09 giây; đưa hàng vào giỏ 97 ms còn 17 ms; thanh toán 114 ms còn 35 ms
- Báo cáo, danh sách cộng tiền ngay trong SQL Server thay vì tải từng dòng về; migration `IndexesForReading` chỉ thêm index, không đổi dữ liệu
- Dữ liệu gửi ra ngoài cửa hàng được nén, còn khoảng 1/4. Số liệu trả về giống bản cũ, `ReportTests` so báo cáo với Domain

## Đã xong

Giai đoạn 1:
- Bán hàng tại quầy (POS), in hóa đơn K80/A5, giữ đơn, bán nợ có hạn mức và chủ duyệt
- Khách hàng, nhà cung cấp, công trình
- Nhập hàng, công nợ phải thu/phải trả, phiếu thu/chi, sao kê, xóa nợ lẻ
- Danh sách hóa đơn, hủy hóa đơn
- Hàng hóa: nhiều đơn vị, bảng giá 4 mức, đổi giá hàng loạt
- Nhập/xuất Excel, báo cáo (tổng quan, doanh thu, lãi gộp, tồn kho, tuổi nợ)
- Người dùng và phân quyền, nhật ký thao tác, sao lưu tự động, cài đặt

Giai đoạn 2:
- Trả hàng: khách trả theo hóa đơn/không hóa đơn, trả nhà cung cấp
- Kiểm kho: chụp tồn, phiếu đếm, duyệt chênh lệch
- Bảo mật và dữ liệu: mật khẩu Argon2id (tự nâng cấp mã PBKDF2 cũ), mã hàng 6 số theo đầu mã nhóm, nạp dữ liệu mẫu
- Bán hàng: chọn tiền mặt, chuyển khoản, MoMo, ZaloPay; bàn phím mệnh giá và tiền thối; bố cục responsive
- Quét mã ở màn hình bán hàng: ô quét mã vạch hoặc nhập mã 6 số, hiện hàng vừa quét và nhảy sang ô số lượng,
  quét tiếp thì hàng trước vào giỏ (để trống = 1); quét bằng camera laptop (ZXing); bàn phím số và nút to cho màn hình cảm ứng;
  tem mã vạch thử ở `docs/tem-ma-vach-thu.html`
- Kết toán thay cho màn hình Ca làm việc: đăng nhập vào thẳng bán hàng (ca tự mở với tiền dự phòng 1.765.000, sửa trong Cài đặt),
  đếm số tờ từng mệnh giá, đối chiếu tiền lý thuyết, chênh lệch, tiền cần nộp, doanh thu theo thanh toán; lưu thì in phiếu kết toán 80mm
  rồi đăng xuất; Đếm dự phòng chỉ đếm để đối chiếu, không lưu
- Góp ý kết toán: ô số tờ trống khi nhập, chỉ còn nút Lưu/Hủy, bàn phím thấp có 00 và OK, Đếm dự phòng có nút về Kết toán,
  Lưu xuất PDF khổ A6 (chưa có máy in); mở app là phóng to; menu trái thu gọn, bán hàng ghim Thanh toán ở đáy, Cài đặt 2 cột cho vừa màn hình
- Bán hàng: giỏ ở trên, ô quét mã + bàn phím (00, OK) + nút chức năng ở dưới; THANH TOÁN mở màn hình thanh toán riêng (cần thu, đã trả,
  còn thiếu, tiền thối); trả kết hợp tiền mặt + chuyển khoản/ví; hoàn tất xuất hóa đơn PDF A5; kết toán lưu xong ở lại màn hình, phiếu PDF A5
- Khuyến mãi: chương trình có ngày bắt đầu/kết thúc, giảm % hoặc số tiền mỗi đơn vị gốc, gán nhiều mặt hàng hoặc cả nhóm; giá bán tự giảm
  trong thời gian chạy, trùng chương trình lấy giá thấp nhất, tắt sớm được. Tra cứu giá: quét/nhập mã xem giá bán, giá sau KM và tồn kho
- Số hóa đơn chỉ có số: nămthángngày.số thứ tự trong ngày (20261220.0001); báo cáo tồn kho hiện số lượng tồn mọi mặt hàng
- Bàn phím ảo nổi (số; chữ và số, kéo dời được) mở từ góc dưới menu trái ở mọi màn hình trừ Bán hàng, Kết toán, Tra cứu giá;
  phím gửi như bàn phím thật nên bộ gõ tiếng Việt vẫn bỏ dấu. Bán hàng: bật camera vẫn giữ bàn phím số
- Đăng xuất ở góc dưới menu trái. Admin (quản trị) toàn quyền, tạo người dùng và tick từng tính năng được dùng (có mẫu Quản lý/Thu ngân/
  Thủ kho/Giao hàng); menu chỉ hiện màn hình được phép. Bán hàng và Tra cứu giá: ô nhập, nút và bàn phím giữ chỗ cố định, camera nổi
  ở góc khung trên nên bật tắt camera/bàn phím không làm giao diện co giãn
- Bán hàng gọn lại: bỏ ghi chú/giao hàng và báo giá khỏi màn bán, nút Thanh toán ngay dưới Tổng cộng, camera cạnh bàn phím số, giỏ hàng
  hiện đủ cột không kéo ngang. Camera đọc khung tới 1920px, nhận cả khung GPU, hiện "Đã đọc: mã"; tem thử có thêm mã QR (dễ đọc hơn)
- Camera bán hàng nằm bên phải bàn phím số (dưới nút Thanh toán), nút Xóa hết (Ctrl+Delete), F12 hoặc nút Máy tính ở menu mở Máy tính Windows.
  Người dùng và phân quyền: bỏ ô giảm giá tối đa, danh sách người dùng có tiêu đề và số lượng, form thêm mới tick sẵn quyền thu ngân,
  nút mẫu Giao hàng không bị cắt
- Quyền mới cho các tab Cài đặt: Cài đặt cửa hàng/máy in, Sao lưu, Nhật ký thao tác (cùng Người dùng và phân quyền) do admin tick cấp;
  người không được cấp chỉ thấy tab Đổi mật khẩu. Người không phải admin không tạo/sửa được tài khoản admin. Đăng xuất bỏ đơn đang bán dở
  và đơn đang giữ. Nút xóa dòng trong giỏ không bị khuyết
- Không cho đăng xuất khi còn việc dở: giỏ hàng có hàng, đang quét, đơn đang treo, đang ở màn thanh toán, phiếu nhập/trả hàng chưa lưu,
  hoặc màn hình đang xử lý; app liệt kê các việc dở cần hoàn tất hay hủy
- Chặn đăng xuất ở mọi màn hình có nhập liệu: form đang sửa khác lúc mới mở/vừa lưu (hàng hóa, khuyến mãi, khách hàng, NCC,
  cài đặt), đổi giá hàng loạt đã xem trước chưa áp dụng, công nợ đang nhập khoản thu/trả, kết toán đang đếm tiền, kiểm kho có số đếm
  chưa lưu, nhập Excel đã chọn file chưa nhập

- Dọn trước khi kết thúc: bỏ hẳn Báo giá và Giao hàng (màn hình, quyền, vai trò "Giao hàng", 4 bảng Quotations/QuotationLines/
  DeliveryNotes/DeliveryLines, cột ForDelivery/ShippingFee/Note của hóa đơn và Note của dòng hóa đơn; migration
  RemoveQuotationsAndDeliveries gỡ luôn quyền/vai trò cũ đã cấp). Bỏ lệnh chốt ca cũ, xuất sao kê Excel không dùng, using thừa
- Sẵn sàng cho hệ thống log tập trung: Serilog đọc cấu hình từ appsettings.json, mỗi dòng log có Application, Machine,
  lệnh nghiệp vụ ghi kèm người làm; chỉ cần thêm sink gửi sang hệ thống log trong cấu hình

## Còn lại (giai đoạn sau)

- Phiếu mượn/trả dụng cụ, bù trừ công nợ, khách đặt cọc
- Nối cân điện tử, hóa đơn điện tử

## Cách kiểm tra

- `dotnet test HardwareHub.slnx` (integration test cần SQL Server tại `Server=.`)
- Web: `cd web && npm run lint && npm run build`. Kịch bản trình duyệt: mở API với một CSDL thử **trống**, rồi
  `HARDWAREHUB_URL=http://127.0.0.1:5180 npm run e2e` (kịch bản tự tạo tài khoản và dữ liệu, nên mỗi lần chạy cần CSDL trống)
- `HardwareHub.exe --smoke` (bản Debug): mở API trên **CSDL thử** ở cổng khác 5180, đặt `Api__BaseUrl` trỏ tới đó; bán thử một đơn rồi mở lần lượt mọi màn hình,
  ghi `SMOKE ok` vào log, chụp hình vào `%TEMP%\HardwareHub-smoke`
