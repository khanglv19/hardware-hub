using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Catalog;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Application.Catalog;

public sealed record UnitInput(string Name, decimal Factor);

/// <param name="UnitName">Tên đơn vị (đơn vị gốc hoặc một đơn vị trong danh sách Units).</param>
public sealed record PriceInput(string UnitName, PriceTier Tier, long Price);

public sealed record CreateProductCommand(
    string Code,
    string Name,
    string BaseUnit,
    IReadOnlyList<UnitInput> Units,
    IReadOnlyList<PriceInput> Prices,
    IReadOnlyList<string> Barcodes,
    Guid? CategoryId = null,
    Guid? BrandId = null,
    string? Aliases = null,
    string? Specification = null,
    bool SoldByWeight = false,
    bool AllowCutting = false,
    decimal MinStock = 0) : ICommand<Guid>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.ManageProducts;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Code) && CategoryId is null) yield return "Chưa nhập mã hàng (hoặc chọn nhóm hàng để tự cấp mã).";
        if (string.IsNullOrWhiteSpace(Name)) yield return "Chưa nhập tên hàng.";
        if (string.IsNullOrWhiteSpace(BaseUnit)) yield return "Chưa chọn đơn vị gốc.";
        foreach (var p in Prices.Where(p => p.Price < 0)) yield return $"Giá {p.UnitName} không được âm.";
        var unitNames = Units.Select(u => u.Name.Trim()).Append(BaseUnit?.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Prices.Where(p => !unitNames.Contains(p.UnitName.Trim()))) yield return $"Đơn vị \"{p.UnitName}\" chưa khai báo.";
    }
}

internal sealed class CreateProductHandler(
    IProductRepository products,
    IRepository<PriceEntry> prices,
    IRepository<Category> categories,
    ICurrentUser user,
    IClock clock) : ICommandHandler<CreateProductCommand, Guid>
{
    public async Task<Guid> HandleAsync(CreateProductCommand cmd, CancellationToken ct)
    {
        if (cmd.Prices.Count > 0 && !user.Can(Permission.ChangePrices)) throw new ForbiddenException("Bạn không có quyền đặt giá bán.");
        var code = cmd.Code?.Trim().ToUpperInvariant() ?? "";
        if (code.Length == 0)
        {
            // Bỏ trống mã: cấp mã 6 số theo đầu mã của nhóm hàng (nhóm 20 → 200001, 200002...).
            var category = cmd.CategoryId is { } cid ? await categories.FindAsync(cid, ct) : null;
            if (category?.CodePrefix is not { } prefix)
                throw new DomainException("Nhóm hàng này chưa có đầu mã, hãy nhập mã hàng.");
            code = await products.NextCodeAsync(prefix, ct);
        }
        if (await products.CodeExistsAsync(code, ct))
            throw new DomainException($"Mã hàng {code} đã tồn tại.");

        var product = Product.Create(code, cmd.Name, cmd.BaseUnit, cmd.CategoryId, cmd.BrandId);
        product.UpdateInfo(cmd.Name, cmd.Aliases, cmd.Specification, cmd.CategoryId, cmd.BrandId, null);
        product.SetFlags(cmd.SoldByWeight, cmd.AllowCutting);
        product.SetMinStock(cmd.MinStock);
        foreach (var unit in cmd.Units) product.AddUnit(unit.Name, unit.Factor);
        foreach (var barcode in cmd.Barcodes) product.AddBarcode(barcode);
        products.Add(product);

        foreach (var price in cmd.Prices)
        {
            var unit = product.Units.Single(u => string.Equals(u.Name, price.UnitName.Trim(), StringComparison.OrdinalIgnoreCase));
            prices.Add(PriceEntry.ForTier(product.Id, unit.Id, price.Tier, new Money(price.Price), clock.Now, user.UserId, "Giá khởi tạo"));
        }
        return product.Id;
    }
}
