# Tiến độ HardwareHub

Ghi chú để tiếp tục công việc giữa các phiên làm việc. Cập nhật mỗi khi xong một mốc.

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

## Đang làm

- Báo giá: phần nghiệp vụ xong và đã test (commit c789b1e): `Quotation`, `SaveQuotationCommand`,
  `CancelQuotationCommand`, `SearchQuotationsQuery`, `GetQuotationQuery`, mẫu in `QuotationPrint`,
  `CheckoutSaleCommand.QuotationId` đánh dấu đã chuyển đơn.
  Việc tiếp theo là màn hình:
  1. POS: nút "Lưu báo giá" (dùng giỏ hàng hiện tại, thêm ô hạn hiệu lực, phí vận chuyển, người nhận).
  2. POS nhận tham số quotationId qua `ShellPage.Current.Select("Pos", id)`: nạp khách (GetCustomerQuery)
     và hàng (tìm theo mã bằng SearchProductsQuery, chưa có query lấy theo Id). Còn hiệu lực thì đặt
     giá sửa tay bằng giá báo; hết hạn thì dùng giá hiện hành và báo cho người bán.
     Khi chốt đơn thì truyền QuotationId.
  3. Trang Báo giá: danh sách, chi tiết, In/PDF, Chuyển thành đơn, Sửa, Hủy; thêm vào Shell và --smoke.

## Còn lại

- Phiếu giao hàng: giao nhiều đợt, phân xe/tài xế, phí giao, tiền thu hộ vào quỹ ca,
  trừ kho khi xuất giao, "tồn đã bán chờ giao"
- Giai đoạn sau: phiếu mượn/trả dụng cụ, giữ hàng cho báo giá, bù trừ công nợ, khách đặt cọc

## Cách kiểm tra

- `dotnet test HardwareHub.slnx` (integration test cần SQL Server tại `Server=.`)
- `HardwareHub.exe --smoke` (bản Debug) mở lần lượt mọi màn hình, ghi `SMOKE ok` vào log
