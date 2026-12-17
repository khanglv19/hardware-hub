namespace HardwareHub.Domain.Pricing;

/// <summary>Nhóm giá: mỗi khách thuộc một nhóm, mỗi nhóm có một bảng giá.</summary>
public enum PriceTier
{
    Retail = 1,     // Lẻ
    Worker = 2,     // Thợ
    Contractor = 3, // Nhà thầu
    Dealer = 4,     // Đại lý
}
