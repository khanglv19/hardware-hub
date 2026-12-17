using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Partners;

public sealed class Supplier : AggregateRoot
{
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string? Phone { get; private set; }
    public string? Address { get; private set; }
    public string? Note { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string SearchKey { get; private set; } = null!;

    private Supplier() { }

    public static Supplier Create(string code, string name, string? phone = null, string? address = null)
    {
        var supplier = new Supplier
        {
            Code = Guard.NotBlank(code, "Mã nhà cung cấp").ToUpperInvariant(),
            Name = Guard.NotBlank(name, "Tên nhà cung cấp"),
            Phone = phone?.Trim(),
            Address = address?.Trim(),
        };
        supplier.SearchKey = TextNormalizer.ToSearchKey(supplier.Code, supplier.Name, supplier.Phone);
        return supplier;
    }

    public void UpdateContact(string name, string? phone, string? address, string? note)
    {
        Name = Guard.NotBlank(name, "Tên nhà cung cấp");
        Phone = phone?.Trim();
        Address = address?.Trim();
        Note = note?.Trim();
        SearchKey = TextNormalizer.ToSearchKey(Code, Name, Phone);
    }

    public void Deactivate() => IsActive = false;
    public void Reactivate() => IsActive = true;
}
