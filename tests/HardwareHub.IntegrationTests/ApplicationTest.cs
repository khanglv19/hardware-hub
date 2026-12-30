using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using HardwareHub.Application;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Documents;
using HardwareHub.Application.Identity;
using HardwareHub.Application.Sales;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Infrastructure;
using HardwareHub.Infrastructure.Persistence;
using HardwareHub.Printing;

namespace HardwareHub.IntegrationTests;

/// <summary>Khung chung: Application + EF Core trên SQL Server thật, mỗi lớp test một CSDL riêng, tạo lại trước mỗi test.</summary>
public abstract class ApplicationTest : IAsyncLifetime
{
    protected ServiceProvider Services { get; }
    protected TestUser Current { get; } = new();
    protected static StoreOptions Store { get; } = new() { AllowNegativeStock = false };

    protected ApplicationTest(string database)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton(Store);
        services.AddSingleton<ICurrentUser>(Current);
        services.AddSingleton(new BackupOptions { Folder = TestDatabase.BackupFolder, KeepDays = 1 });
        services.AddApplication();
        services.AddInfrastructure(TestDatabase.ConnectionString(database));
        services.AddSingleton<IDocumentRenderer, DocumentRenderer>();
        Services = services.BuildServiceProvider();
    }

    public async Task InitializeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HardwareHubDbContext>();
        await db.Database.EnsureDeletedAsync();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
    }

    public Task DisposeAsync() => Services.DisposeAsync().AsTask();

    protected async Task<T> Send<T>(ICommand<T> command)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(command);
    }

    protected async Task<T> Query<T>(IQuery<T> query)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(query);
    }

    /// <summary>Bán qua đúng đường của app: đưa hàng vào giỏ, chọn khách rồi thanh toán theo tổng đang hiển thị.</summary>
    protected async Task<CheckoutResult> Sell(Guid? customerId, IReadOnlyList<(Guid ProductId, Guid UnitId, decimal Quantity)> lines, IReadOnlyList<CheckoutPayment> payments)
    {
        await Send(new ClearCartCommand());
        var cart = await Send(new ChangeCartCustomerCommand(customerId));
        foreach (var (productId, unitId, quantity) in lines) cart = await Send(new AddCartItemCommand(productId, unitId, quantity));
        return await Send(new CheckoutOrderCommand(cart.Total, payments));
    }

    /// <summary>Mở ca với số tiền đầu ca cho trước; khi chạy thật ca tự mở với tiền dự phòng trong cài đặt.</summary>
    protected async Task<Guid> OpenShift(long openingCash)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HardwareHubDbContext>();
        var shift = db.Shifts.Add(Shift.Open(Current.UserId, new Money(openingCash), ShopTime.Now)).Entity;
        await db.SaveChangesAsync();
        return shift.Id;
    }

    /// <summary>Tiền mặt lý thuyết của ca đang mở. API cố ý không trả số này trước khi thu ngân đếm xong.</summary>
    protected Task<long> ExpectedCash() => Db(async db =>
        (await db.Shifts.AsNoTracking().SingleAsync(s => s.CashierId == Current.UserId && s.Status == ShiftStatus.Open)).ExpectedCash.Amount);

    protected async Task<SignedInUser> SignIn(string username, string password) => (await Send(new SignInCommand(username, password))).User;

    protected async Task<T> Db<T>(Func<HardwareHubDbContext, Task<T>> read)
    {
        await using var scope = Services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<HardwareHubDbContext>());
    }

    protected sealed class TestUser : ICurrentUser
    {
        private SignedInUser? _user;
        public void SignIn(SignedInUser user) => _user = user;
        public Guid UserId => _user?.Id ?? Guid.Empty;
        public string DisplayName => _user?.DisplayName ?? "test";
        public Role Roles => _user?.Roles ?? Role.None;
        public bool IsAuthenticated => _user is not null;
    }
}
