using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Catalog;

/// <summary>
/// Nhóm hàng dạng cây: Sắt thép &gt; Thép cây &gt; Thép vằn.
/// Mỗi nhóm có đầu mã 2 chữ số: mã hàng 6 số = đầu mã nhóm + 4 số thứ tự (nhóm 10 → 100001, 100002...).
/// </summary>
public sealed class Category : AggregateRoot
{
    public const int PrefixLength = 2;
    public const int SequenceLength = 4;

    public string Name { get; private set; } = null!;
    public Guid? ParentId { get; private set; }
    public string? CodePrefix { get; private set; }

    private Category() { }

    public static Category Create(string name, Guid? parentId = null, string? codePrefix = null)
    {
        var category = new Category { Name = Guard.NotBlank(name, "Tên nhóm hàng"), ParentId = parentId };
        category.SetCodePrefix(codePrefix);
        return category;
    }

    public void Rename(string name) => Name = Guard.NotBlank(name, "Tên nhóm hàng");

    public void SetCodePrefix(string? codePrefix)
    {
        var prefix = string.IsNullOrWhiteSpace(codePrefix) ? null : codePrefix.Trim();
        if (prefix is not null && (prefix.Length != PrefixLength || !prefix.All(char.IsAsciiDigit) || prefix[0] == '0'))
            throw new DomainException($"Đầu mã nhóm hàng phải là {PrefixLength} chữ số, từ 10 đến 99.");
        CodePrefix = prefix;
    }

    /// <summary>Đầu mã của một mã hàng dạng số 6 chữ số, ví dụ "100001" → "10".</summary>
    public static string? PrefixOf(string? productCode) =>
        productCode is { Length: PrefixLength + SequenceLength } c && c.All(char.IsAsciiDigit) && c[0] != '0' ? c[..PrefixLength] : null;

    public void MoveTo(Guid? parentId)
    {
        if (parentId == Id) throw new DomainException("Nhóm hàng không thể là cha của chính nó.");
        ParentId = parentId;
    }
}
