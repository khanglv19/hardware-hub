using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HardwareHub.Infrastructure.Persistence;

/// <summary>Dùng cho lệnh dotnet ef migrations khi phát triển.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<HardwareHubDbContext>
{
    public HardwareHubDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<HardwareHubDbContext>()
            .UseSqlServer("Server=.;Database=HardwareHub;Trusted_Connection=True;TrustServerCertificate=True")
            .Options);
}
