using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Catalog;

/// <summary>
/// Mặt hàng. Tồn kho luôn tính theo đơn vị gốc (số thập phân), các đơn vị khác quy đổi về đơn vị gốc.
/// Sửa hệ số quy đổi không ảnh hưởng chứng từ cũ vì dòng chứng từ lưu bản chụp hệ số tại thời điểm lập.
/// </summary>
public sealed class Product : AggregateRoot
{
    private readonly List<ProductUnit> _units = [];
    private readonly List<ProductBarcode> _barcodes = [];

    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    /// <summary>Tên thợ hay gọi, cách nhau dấu phẩy: "co 21, cút 21".</summary>
    public string? Aliases { get; private set; }
    public string? Specification { get; private set; }
    public Guid? CategoryId { get; private set; }
    public Guid? BrandId { get; private set; }
    public Quantity MinStock { get; private set; }
    public string? Location { get; private set; }
    /// <summary>Bán theo cân thực tế (thép cuộn, đinh) thay vì theo barem.</summary>
    public bool SoldByWeight { get; private set; }
    public bool AllowCutting { get; private set; }
    public bool IsDiscontinued { get; private set; }
    /// <summary>Chuỗi không dấu gộp mã, tên, tên gọi tắt để tìm nhanh.</summary>
    public string SearchKey { get; private set; } = null!;

    public IReadOnlyList<ProductUnit> Units => _units;
    public IReadOnlyList<ProductBarcode> Barcodes => _barcodes;
    public ProductUnit BaseUnit => _units.Single(u => u.IsBase);

    private Product() { }

    public static Product Create(string code, string name, string baseUnitName, Guid? categoryId = null, Guid? brandId = null)
    {
        var product = new Product
        {
            Code = Guard.NotBlank(code, "Mã hàng").ToUpperInvariant(),
            Name = Guard.NotBlank(name, "Tên hàng"),
            CategoryId = categoryId,
            BrandId = brandId,
        };
        product._units.Add(ProductUnit.Create(baseUnitName, 1, isBase: true));
        product.RefreshSearchKey();
        return product;
    }

    public void UpdateInfo(string name, string? aliases, string? specification, Guid? categoryId, Guid? brandId, string? location)
    {
        Name = Guard.NotBlank(name, "Tên hàng");
        Aliases = aliases?.Trim();
        Specification = specification?.Trim();
        CategoryId = categoryId;
        BrandId = brandId;
        Location = location?.Trim();
        RefreshSearchKey();
    }

    public void SetFlags(bool soldByWeight, bool allowCutting)
    {
        SoldByWeight = soldByWeight;
        AllowCutting = allowCutting;
    }

    public void SetMinStock(Quantity minStock)
    {
        if (minStock.IsNegative) throw new DomainException("Tồn tối thiểu không được âm.");
        MinStock = minStock;
    }

    public ProductUnit AddUnit(string name, decimal factor)
    {
        if (_units.Any(u => string.Equals(u.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new DomainException($"Đơn vị \"{name}\" đã có.");
        var unit = ProductUnit.Create(name, factor, isBase: false);
        _units.Add(unit);
        return unit;
    }

    public void ChangeUnitFactor(Guid unitId, decimal factor) => GetUnit(unitId).ChangeFactor(factor);

    public ProductUnit GetUnit(Guid unitId) =>
        _units.SingleOrDefault(u => u.Id == unitId) ?? throw new DomainException("Đơn vị tính không thuộc mặt hàng này.");

    public void AddBarcode(string code, Guid? unitId = null)
    {
        if (unitId is { } id) GetUnit(id);
        if (_barcodes.Any(b => b.Code == code.Trim())) return;
        _barcodes.Add(ProductBarcode.Create(code, unitId));
        RefreshSearchKey();
    }

    public void Discontinue() => IsDiscontinued = true;
    public void Reactivate() => IsDiscontinued = false;

    private void RefreshSearchKey() =>
        SearchKey = TextNormalizer.ToSearchKey(Code, Name, Aliases, Specification);
}
