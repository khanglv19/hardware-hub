using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Catalog;

/// <summary>
/// Một đơn vị bán/nhập của mặt hàng và hệ số quy đổi về đơn vị gốc.
/// Ví dụ thép phi 10: đơn vị gốc "kg" (hệ số 1), "cây" hệ số 7,21, "tấn" hệ số 1000.
/// </summary>
public sealed class ProductUnit : Entity
{
    public string Name { get; private set; } = null!;
    public decimal Factor { get; private set; }
    public bool IsBase { get; private set; }

    private ProductUnit() { }

    internal static ProductUnit Create(string name, decimal factor, bool isBase)
    {
        if (factor <= 0) throw new DomainException("Hệ số quy đổi phải lớn hơn 0.");
        if (isBase && factor != 1) throw new DomainException("Đơn vị gốc phải có hệ số 1.");
        return new ProductUnit { Name = Guard.NotBlank(name, "Tên đơn vị"), Factor = factor, IsBase = isBase };
    }

    internal void ChangeFactor(decimal factor)
    {
        if (IsBase) throw new DomainException("Không thể đổi hệ số của đơn vị gốc.");
        if (factor <= 0) throw new DomainException("Hệ số quy đổi phải lớn hơn 0.");
        Factor = factor;
    }

    public Quantity ToBase(Quantity quantity) => quantity * Factor;
}
