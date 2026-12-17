using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

/// <summary>Các mức giá đang hiệu lực của một đơn vị hàng cho một khách.</summary>
public sealed record EffectivePrices(long? CustomerPrice, long? TierPrice, long? RetailPrice);

public interface IPricingReadService
{
    Task<IReadOnlyDictionary<Guid, EffectivePrices>> GetEffectivePricesAsync(
        Customer customer, IReadOnlyCollection<Guid> productUnitIds, DateTime at, CancellationToken ct);
}

public interface ICreditReadService
{
    Task<CreditCheck> GetCreditCheckAsync(Customer customer, DateOnly today, Guid? approvedBy, CancellationToken ct);
    Task<DateTime?> GetOldestOpenDebtDateAsync(Guid customerId, CancellationToken ct);
}
