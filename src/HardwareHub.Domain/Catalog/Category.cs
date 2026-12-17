using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Catalog;

/// <summary>Nhóm hàng dạng cây: Sắt thép &gt; Thép cây &gt; Thép vằn.</summary>
public sealed class Category : AggregateRoot
{
    public string Name { get; private set; } = null!;
    public Guid? ParentId { get; private set; }

    private Category() { }

    public static Category Create(string name, Guid? parentId = null) =>
        new() { Name = Guard.NotBlank(name, "Tên nhóm hàng"), ParentId = parentId };

    public void Rename(string name) => Name = Guard.NotBlank(name, "Tên nhóm hàng");

    public void MoveTo(Guid? parentId)
    {
        if (parentId == Id) throw new DomainException("Nhóm hàng không thể là cha của chính nó.");
        ParentId = parentId;
    }
}
