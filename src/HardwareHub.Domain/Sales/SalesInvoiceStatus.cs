namespace HardwareHub.Domain.Sales;

public enum SalesInvoiceStatus
{
    Draft = 1,     // Đang lập
    // 2: giữ tạm (đã bỏ, đơn treo nằm ở CounterOrder), không dùng lại số này
    Completed = 3, // Đã thanh toán/ghi nợ, đã trừ kho
    Cancelled = 4, // Đã hủy (không bao giờ xóa)
}
