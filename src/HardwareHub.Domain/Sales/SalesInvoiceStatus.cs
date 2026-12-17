namespace HardwareHub.Domain.Sales;

public enum SalesInvoiceStatus
{
    Draft = 1,     // Đang lập
    OnHold = 2,    // Giữ đơn tạm (khách đi lấy thêm tiền)
    Completed = 3, // Đã thanh toán/ghi nợ, đã trừ kho
    Cancelled = 4, // Đã hủy (không bao giờ xóa)
}
