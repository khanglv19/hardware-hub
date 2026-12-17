using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Catalog;

/// <summary>Một mặt hàng có thể có nhiều mã vạch (mỗi nhà sản xuất/đợt hàng một mã).</summary>
public sealed class ProductBarcode : Entity
{
    public string Code { get; private set; } = null!;
    public Guid? ProductUnitId { get; private set; }

    private ProductBarcode() { }

    internal static ProductBarcode Create(string code, Guid? productUnitId) =>
        new() { Code = Guard.NotBlank(code, "Mã vạch"), ProductUnitId = productUnitId };
}
