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

- Báo giá: domain `Quotation` xong; `SaleLineResolver` tách ra dùng chung với bán hàng;
  `CheckoutSaleCommand.QuotationId` đánh dấu báo giá đã chuyển đơn.
  Còn: use case lưu/hủy/tìm/xem báo giá, EF config + migration, mẫu in, màn hình Báo giá,
  nút "Lưu báo giá" ở POS và "Chuyển thành đơn" (POS nhận tham số quotationId), test.

## Còn lại

- Phiếu giao hàng: giao nhiều đợt, phân xe/tài xế, phí giao, tiền thu hộ vào quỹ ca,
  trừ kho khi xuất giao, "tồn đã bán chờ giao"
- Giai đoạn sau: phiếu mượn/trả dụng cụ, giữ hàng cho báo giá, bù trừ công nợ, khách đặt cọc

## Cách kiểm tra

- `dotnet test HardwareHub.slnx` (integration test cần SQL Server tại `Server=.`)
- `HardwareHub.exe --smoke` (bản Debug) mở lần lượt mọi màn hình, ghi `SMOKE ok` vào log
