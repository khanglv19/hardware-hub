using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Pricing;
using HardwareHub.Domain.Purchasing;
using HardwareHub.Domain.Sales;
using HardwareHub.Infrastructure.Persistence;
using HardwareHub.Infrastructure.Persistence.Repositories;
using HardwareHub.Infrastructure.ReadServices;
using HardwareHub.Infrastructure.Services;

namespace HardwareHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<HardwareHubDbContext>(o => o.UseSqlServer(connectionString));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<DatabaseInitializer>();

        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IShiftRepository, ShiftRepository>();
        services.AddScoped<IDebtRepository, DebtRepository>();
        services.AddScoped<IStockRepository, StockRepository>();
        services.AddScoped<IRepository<SalesInvoice>, Repository<SalesInvoice>>();
        services.AddScoped<IRepository<PurchaseReceipt>, Repository<PurchaseReceipt>>();
        services.AddScoped<IRepository<PriceEntry>, Repository<PriceEntry>>();
        services.AddScoped<IRepository<Supplier>, Repository<Supplier>>();

        services.AddScoped<IProductReadService, ProductReadService>();
        services.AddScoped<IPricingReadService, PricingReadService>();
        services.AddScoped<ICreditReadService, CreditReadService>();

        services.AddScoped<IDocumentNumberGenerator, DocumentNumberGenerator>();
        services.AddSingleton<IClock, VietnamClock>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        return services;
    }
}
