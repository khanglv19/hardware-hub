using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Settings;
using HardwareHub.Domain.Catalog;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Application.Sales;

/// <summary>Một dòng đơn đã tra hàng và giá. <paramref name="Price"/> null = đơn vị này chưa có giá bán.</summary>
internal sealed record PricedLine(CounterOrderLine Line, Product Product, ProductUnit Unit, SalePrice? Price)
{
    public bool CanSell => Price is not null && !Product.IsDiscontinued;
}

/// <summary>Đơn đã tính giá. <paramref name="Draft"/> là hóa đơn nháp chứa các dòng bán được, tổng đã làm tròn.</summary>
internal sealed record PricedOrder(Customer Customer, IReadOnlyList<PricedLine> Lines, SalesInvoice Draft);

/// <summary>
/// Nơi duy nhất tính tiền cho đơn tại quầy: giỏ hàng hiển thị và lúc thanh toán dùng chung nên không bao giờ lệch nhau.
/// App tính tiền chỉ gửi mặt hàng và số lượng, không gửi giá.
/// </summary>
internal sealed class OrderPricer(
    ICustomerRepository customers,
    IProductRepository products,
    IPricingReadService pricing,
    IStoreSettings settings,
    IClock clock)
{
    public async Task<PricedOrder> PriceAsync(CounterOrder order, CancellationToken ct)
    {
        var now = clock.Now;
        var customer = order.CustomerId is { } id
            ? await customers.FindAsync(id, ct) ?? throw new NotFoundException("khách hàng", id)
            : await customers.GetWalkInAsync(ct);
        var rounding = (await settings.GetStoreAsync(ct)).Rounding();

        var productMap = (await products.GetManyAsync(order.Lines.Select(l => l.ProductId).Distinct(), ct)).ToDictionary(p => p.Id);
        var prices = await pricing.GetEffectivePricesAsync(customer, order.Lines.Select(l => l.ProductUnitId).Distinct().ToList(), now, ct);

        var draft = SalesInvoice.Start(customer.Id, order.CashierId, now);
        draft.ChangeCustomer(customer.Id, order.CustomerProjectId, order.ReceiverName);
        var lines = new List<PricedLine>(order.Lines.Count);
        foreach (var line in order.Lines.OrderBy(l => l.Position))
        {
            var product = productMap.GetValueOrDefault(line.ProductId) ?? throw new NotFoundException("mặt hàng", line.ProductId);
            var unit = product.GetUnit(line.ProductUnitId);
            var priced = new PricedLine(line, product, unit, prices.GetValueOrDefault(unit.Id)?.Resolve(rounding));
            lines.Add(priced);
            if (priced is { CanSell: true, Price: { } price })
                draft.AddLine(new SaleLineItem(product.Id, unit.Id, product.Name, unit.Name, unit.Factor, line.Quantity, new Money(price.Price), price.Source));
        }
        draft.RoundTotal(rounding);
        return new PricedOrder(customer, lines, draft);
    }
}
