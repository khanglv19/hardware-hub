using Microsoft.EntityFrameworkCore;
using QLCH.Domain.Partners;

namespace QLCH.Infrastructure.Persistence;

/// <summary>Chạy migration và tạo dữ liệu bắt buộc (khách lẻ) khi khởi động app.</summary>
public sealed class DatabaseInitializer(QlchDbContext db)
{
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await db.Database.MigrateAsync(ct);

        if (!await db.Customers.AnyAsync(c => c.IsWalkIn, ct))
        {
            db.Customers.Add(Customer.CreateWalkIn());
            await db.SaveChangesAsync(ct);
        }
    }
}
