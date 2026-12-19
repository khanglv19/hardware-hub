using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Partners;

namespace HardwareHub.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.ToTable("Customers", "partners");
        b.Property(x => x.Code).HasMaxLength(50);
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.Phone).HasMaxLength(50);
        b.HasIndex(x => x.Phone);
        b.Property(x => x.SearchKey).HasMaxLength(500);
        b.HasIndex(x => x.SearchKey);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.Ignore(x => x.CanBuyOnCredit);
        b.HasMany(x => x.Projects).WithOne().HasForeignKey("CustomerId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Projects).AutoInclude();
    }
}

internal sealed class CustomerProjectConfiguration : IEntityTypeConfiguration<CustomerProject>
{
    public void Configure(EntityTypeBuilder<CustomerProject> b) => b.ToTable("CustomerProjects", "partners");
}

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> b)
    {
        b.ToTable("Suppliers", "partners");
        b.Property(x => x.Code).HasMaxLength(50);
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.SearchKey).HasMaxLength(500);
        b.Property(x => x.Note).HasMaxLength(1000);
    }
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users", "identity");
        b.Property(x => x.Username).HasMaxLength(50);
        b.HasIndex(x => x.Username).IsUnique();
        b.Property(x => x.PasswordHash).HasMaxLength(200);
        b.Property(x => x.MaxDiscountPercent).HasPrecision(5, 2);
        b.Ignore(x => x.Permissions);
        b.Ignore(x => x.IsAdmin);
    }
}
