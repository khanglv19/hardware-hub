using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Catalog;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Purchasing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Infrastructure.Persistence;

public sealed class HardwareHubDbContext(DbContextOptions<HardwareHubDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<PriceEntry> PriceEntries => Set<PriceEntry>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();
    public DbSet<PurchaseReceipt> PurchaseReceipts => Set<PurchaseReceipt>();
    public DbSet<SalesReturn> SalesReturns => Set<SalesReturn>();
    public DbSet<Quotation> Quotations => Set<Quotation>();
    public DbSet<DeliveryNote> DeliveryNotes => Set<DeliveryNote>();
    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();
    public DbSet<StockItem> StockItems => Set<StockItem>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<StockCount> StockCounts => Set<StockCount>();
    public DbSet<DebtItem> DebtItems => Set<DebtItem>();
    public DbSet<DebtPayment> DebtPayments => Set<DebtPayment>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<User> Users => Set<User>();
    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Tiền: bigint (đồng). Số lượng: decimal(18,3). Giá vốn/hệ số: decimal(18,4).
        builder.Properties<Money>().HaveConversion<MoneyConverter>();
        builder.Properties<Quantity>().HaveConversion<QuantityConverter>().HavePrecision(18, Quantity.Scale);
        builder.Properties<decimal>().HavePrecision(18, 4);
        builder.Properties<string>().HaveMaxLength(256);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(HardwareHubDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clr = entityType.ClrType;
            if (!typeof(Entity).IsAssignableFrom(clr)) continue;

            // Id do domain tự sinh (Guid v7) → EF không được coi là "sinh khi thêm",
            // nếu không thì dòng con mới thêm vào aggregate cũ sẽ bị hiểu nhầm là sửa.
            modelBuilder.Entity(clr).Property(nameof(Entity.Id)).ValueGeneratedNever();

            if (typeof(AggregateRoot).IsAssignableFrom(clr))
            {
                modelBuilder.Entity(clr).Ignore(nameof(AggregateRoot.DomainEvents));
                modelBuilder.Entity(clr).Property(nameof(AggregateRoot.RowVersion)).IsRowVersion();
            }
        }
    }

    private sealed class MoneyConverter() : ValueConverter<Money, long>(m => m.Amount, v => new Money(v));
    private sealed class QuantityConverter() : ValueConverter<Quantity, decimal>(q => q.Value, v => new Quantity(v));
}

/// <summary>Bộ đếm số chứng từ theo loại và năm.</summary>
public sealed class DocumentSequence
{
    public string Prefix { get; set; } = null!;
    public int Year { get; set; }
    public int LastValue { get; set; }
}

/// <summary>Một dòng nhật ký thao tác. Chỉ ghi thêm.</summary>
public sealed class AuditEntry
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    public Guid UserId { get; set; }
    public string UserName { get; set; } = null!;
    public string Action { get; set; } = null!;
    public string? Details { get; set; }
}
