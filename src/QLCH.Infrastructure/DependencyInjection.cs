using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QLCH.Application.Abstractions.Persistence;
using QLCH.Application.Abstractions.Services;
using QLCH.Application.Catalog;
using QLCH.Application.Sales;
using QLCH.Domain.Common;
using QLCH.Domain.Partners;
using QLCH.Domain.Pricing;
using QLCH.Domain.Purchasing;
using QLCH.Domain.Sales;
using QLCH.Infrastructure.Persistence;
using QLCH.Infrastructure.Persistence.Repositories;
using QLCH.Infrastructure.ReadServices;
using QLCH.Infrastructure.Services;

namespace QLCH.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<QlchDbContext>(o => o.UseSqlServer(connectionString));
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
