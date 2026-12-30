using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Catalog;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HardwareHub.Infrastructure.Persistence.Configurations;

internal sealed class CounterOrderConfiguration : IEntityTypeConfiguration<CounterOrder>
{
    public void Configure(EntityTypeBuilder<CounterOrder> b)
    {
        b.ToTable("CounterOrders", "sales");
        b.Property(x => x.Number).HasMaxLength(30);
        b.HasIndex(x => x.Number).IsUnique();
        // Mỗi lần quét đều tìm giỏ đang mở. Bảng giữ mọi đơn đã bán nhiều năm, index này chỉ giữ vài đơn chưa xong
        b.HasIndex(x => new { x.CashierId, x.Status, x.CreatedAt })
            .HasFilter($"[Status] IN ({(int)CounterOrderStatus.Active}, {(int)CounterOrderStatus.Held})");
        b.Property(x => x.ReceiverName).HasMaxLength(200);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CashierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SalesInvoice>().WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("CounterOrderId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).AutoInclude();
    }
}

internal sealed class CounterOrderLineConfiguration : IEntityTypeConfiguration<CounterOrderLine>
{
    public void Configure(EntityTypeBuilder<CounterOrderLine> b)
    {
        b.ToTable("CounterOrderLines", "sales");
        b.Property(x => x.ProductName).HasMaxLength(300);
        b.Property(x => x.UnitName).HasMaxLength(50);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CounterActionConfiguration : IEntityTypeConfiguration<CounterAction>
{
    public void Configure(EntityTypeBuilder<CounterAction> b)
    {
        // Không đặt khóa ngoại tới đơn: nhật ký phải đứng độc lập với dữ liệu nó ghi lại.
        b.ToTable("CounterActions", "sales");
        b.Property(x => x.CashierName).HasMaxLength(100);
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
        b.Property(x => x.ProductName).HasMaxLength(300);
        b.Property(x => x.UnitName).HasMaxLength(50);
        b.Property(x => x.Details).HasMaxLength(-1);
        b.HasIndex(x => x.At);
        b.HasIndex(x => new { x.ShiftId, x.Kind });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CashierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LoginSessionConfiguration : IEntityTypeConfiguration<LoginSession>
{
    public void Configure(EntityTypeBuilder<LoginSession> b)
    {
        b.ToTable("LoginSessions", "identity");
        b.Property(x => x.TokenHash).HasMaxLength(64).IsUnicode(false);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SettingEntryConfiguration : IEntityTypeConfiguration<SettingEntry>
{
    public void Configure(EntityTypeBuilder<SettingEntry> b)
    {
        b.ToTable("Settings", "system");
        b.HasKey(x => x.Name);
        b.Property(x => x.Name).HasMaxLength(50);
        b.Property(x => x.Value).HasMaxLength(-1);
    }
}

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> b)
    {
        b.ToTable("IdempotencyKeys", "system");
        b.HasKey(x => new { x.UserId, x.Key });
        b.Property(x => x.Key).HasMaxLength(64);
        b.Property(x => x.Command).HasMaxLength(100);
        b.Property(x => x.RequestHash).HasMaxLength(64).IsUnicode(false);
        b.Property(x => x.ResultJson).HasMaxLength(-1);
        b.HasIndex(x => x.CreatedAt);
    }
}
