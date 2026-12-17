using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace QLCH.Infrastructure.Persistence;

/// <summary>Dùng cho lệnh dotnet ef migrations khi phát triển.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<QlchDbContext>
{
    public QlchDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<QlchDbContext>()
            .UseSqlServer("Server=.;Database=QLCH;Trusted_Connection=True;TrustServerCertificate=True")
            .Options);
}
