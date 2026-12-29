using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Catalog;
using HardwareHub.Application.Partners;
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
        services.AddDbContext<HardwareHubDbContext>(o => o.UseSqlServer(connectionString, sql => sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<DatabaseInitializer>();

        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IShiftRepository, ShiftRepository>();
        services.AddScoped<ICounterOrderRepository, CounterOrderRepository>();
        services.AddScoped<ILoginSessionRepository, LoginSessionRepository>();
        services.AddScoped<IDebtRepository, DebtRepository>();
        services.AddScoped<IStockRepository, StockRepository>();
        services.AddScoped<IRepository<SalesInvoice>, ExclusiveRepository<SalesInvoice>>();
        services.AddScoped<IRepository<PurchaseReceipt>, Repository<PurchaseReceipt>>();
        services.AddScoped<IRepository<SalesReturn>, Repository<SalesReturn>>();
        services.AddScoped<IRepository<PurchaseReturn>, Repository<PurchaseReturn>>();
        services.AddScoped<Application.Sales.IReturnReadService, ReturnReadService>();
        services.AddScoped<IRepository<Domain.Inventory.StockCount>, ExclusiveRepository<Domain.Inventory.StockCount>>();
        services.AddScoped<Application.Inventory.IStockCountReadService, StockCountReadService>();
        services.AddScoped<IRepository<PriceEntry>, Repository<PriceEntry>>();
        services.AddScoped<IRepository<Promotion>, Repository<Promotion>>();
        services.AddScoped<Application.Pricing.IPromotionReadService, PromotionReadService>();
        services.AddScoped<IRepository<Domain.Catalog.Category>, Repository<Domain.Catalog.Category>>();
        services.AddScoped<IRepository<Domain.Catalog.Brand>, Repository<Domain.Catalog.Brand>>();
        services.AddScoped<ISupplierRepository, SupplierRepository>();
        services.AddScoped<IRepository<Supplier>>(sp => sp.GetRequiredService<ISupplierRepository>());

        services.AddScoped<IProductReadService, ProductReadService>();
        services.AddScoped<IProductAdminReadService, ProductAdminReadService>();
        services.AddScoped<Application.Reports.IReportReadService, ReportReadService>();
        services.AddScoped<Application.Reports.IReportCopySource, ReportCopySource>();
        services.AddScoped<IPricingReadService, PricingReadService>();
        services.AddScoped<ICreditReadService, CreditReadService>();
        services.AddScoped<IPartnerReadService, PartnerReadService>();
        services.AddScoped<ISalesReadService, SalesReadService>();
        services.AddScoped<ICounterLogReadService, CounterLogReadService>();
        services.AddScoped<Application.Debts.IDebtReadService, DebtReadService>();
        services.AddScoped<Application.Purchasing.IPurchaseReadService, PurchaseReadService>();

        services.AddScoped<IDocumentNumberGenerator, DocumentNumberGenerator>();
        services.AddSingleton<IClock, VietnamClock>();
        services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();
        services.AddSingleton<Application.DataExchange.ISpreadsheetService, DataExchange.SpreadsheetService>();
        services.AddScoped<Application.DataExchange.IImportLookup, DataExchange.ImportLookup>();
        services.AddScoped<Application.Behaviors.IAuditTrail, AuditTrail>();
        services.AddScoped<Application.Behaviors.IAuditReadService, AuditReadService>();
        services.AddScoped<Application.Identity.IUserReadService, UserReadService>();
        services.AddScoped<IBackupService, BackupService>();
        services.AddScoped<Application.Settings.IStoreSettings, StoreSettings>();
        services.AddScoped<Application.Behaviors.IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<Application.Identity.IFailedSignInRecorder, FailedSignInRecorder>();
        services.TryAddSingleton(new BackupOptions());
        services.TryAddSingleton(new StoreOptions());
        return services;
    }
}
