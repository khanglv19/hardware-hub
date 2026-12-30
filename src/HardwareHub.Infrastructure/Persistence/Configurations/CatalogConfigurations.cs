using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HardwareHub.Domain.Catalog;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Infrastructure.Persistence.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("Products", "catalog");
        b.Property(p => p.Code).HasMaxLength(50);
        b.HasIndex(p => p.Code).IsUnique();
        b.Property(p => p.SearchKey).HasMaxLength(1000);
        b.HasIndex(p => p.SearchKey);
        b.Property(p => p.Aliases).HasMaxLength(500);
        b.Ignore(p => p.BaseUnit);
        b.HasOne<Category>().WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Brand>().WithMany().HasForeignKey(p => p.BrandId).OnDelete(DeleteBehavior.Restrict);

        b.HasMany(p => p.Units).WithOne().HasForeignKey("ProductId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.Units).AutoInclude();
        b.HasMany(p => p.Barcodes).WithOne().HasForeignKey("ProductId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.Barcodes).AutoInclude();
    }
}

internal sealed class ProductUnitConfiguration : IEntityTypeConfiguration<ProductUnit>
{
    public void Configure(EntityTypeBuilder<ProductUnit> b)
    {
        b.ToTable("ProductUnits", "catalog");
        b.HasIndex("ProductId").IncludeProperties(nameof(ProductUnit.Name), nameof(ProductUnit.Factor), nameof(ProductUnit.IsBase));
        b.Property(u => u.Name).HasMaxLength(50);
    }
}

internal sealed class ProductBarcodeConfiguration : IEntityTypeConfiguration<ProductBarcode>
{
    public void Configure(EntityTypeBuilder<ProductBarcode> b)
    {
        b.ToTable("ProductBarcodes", "catalog");
        b.Property(x => x.Code).HasMaxLength(64);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.ToTable("Categories", "catalog");
        b.Property(c => c.CodePrefix).HasMaxLength(Category.PrefixLength).IsUnicode(false);
        b.HasIndex(c => c.CodePrefix).IsUnique().HasFilter("[CodePrefix] IS NOT NULL");
    }
}

internal sealed class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> b)
    {
        b.ToTable("Brands", "catalog");
        b.HasIndex(x => x.Name).IsUnique();
    }
}

internal sealed class PromotionConfiguration : IEntityTypeConfiguration<Promotion>
{
    public void Configure(EntityTypeBuilder<Promotion> b)
    {
        b.ToTable("Promotions", "pricing");
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.Ignore(x => x.DiscountText);
        b.HasMany(x => x.Items).WithOne().HasForeignKey("PromotionId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Items).AutoInclude();
        b.HasIndex(x => new { x.IsActive, x.StartDate, x.EndDate });
    }
}

internal sealed class PromotionItemConfiguration : IEntityTypeConfiguration<PromotionItem>
{
    public void Configure(EntityTypeBuilder<PromotionItem> b)
    {
        b.ToTable("PromotionItems", "pricing");
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.ProductId);
    }
}

internal sealed class PriceEntryConfiguration : IEntityTypeConfiguration<PriceEntry>
{
    public void Configure(EntityTypeBuilder<PriceEntry> b)
    {
        b.ToTable("PriceEntries", "pricing");
        b.Property(x => x.Reason).HasMaxLength(500);
        b.HasIndex(x => new { x.ProductUnitId, x.Tier, x.CustomerId, x.EffectiveFrom }).IncludeProperties(x => new { x.Price, x.ProductId });
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductUnit>().WithMany().HasForeignKey(x => x.ProductUnitId).OnDelete(DeleteBehavior.Restrict);
    }
}
