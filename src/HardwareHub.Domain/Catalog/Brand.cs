using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Catalog;

/// <summary>Thương hiệu: Hòa Phát, Bình Minh, Rạng Đông...</summary>
public sealed class Brand : AggregateRoot
{
    public string Name { get; private set; } = null!;

    private Brand() { }

    public static Brand Create(string name) => new() { Name = Guard.NotBlank(name, "Tên thương hiệu") };

    public void Rename(string name) => Name = Guard.NotBlank(name, "Tên thương hiệu");
}
