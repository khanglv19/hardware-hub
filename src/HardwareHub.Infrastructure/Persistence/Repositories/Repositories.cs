using Microsoft.EntityFrameworkCore;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Catalog;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Infrastructure.Persistence.Repositories;

internal class Repository<T>(HardwareHubDbContext db) : IRepository<T> where T : AggregateRoot
{
    protected HardwareHubDbContext Db { get; } = db;

    public virtual async Task<T?> FindAsync(Guid id, CancellationToken ct) =>
        Db.Set<T>().Local.FirstOrDefault(e => e.Id == id)
        ?? await Db.Set<T>().FirstOrDefaultAsync(e => e.Id == id, ct);

    public void Add(T aggregate) => Db.Set<T>().Add(aggregate);
}

/// <summary>
/// Dành cho chứng từ mà hai thao tác cùng lúc có thể làm sai nhưng <c>rowversion</c> không phát hiện, vì thao tác chỉ thêm dòng con
/// (tiền vào ca đang kết toán) hoặc thêm chứng từ khác (trả hàng của hóa đơn đang hủy). Trong transaction, ai lấy ra trước thì
/// giữ tới khi ghi xong; người sau đợi rồi đọc dữ liệu mới nhất.
/// </summary>
internal class ExclusiveRepository<T>(HardwareHubDbContext db) : Repository<T>(db) where T : AggregateRoot
{
    public override async Task<T?> FindAsync(Guid id, CancellationToken ct)
    {
        if (Db.Database.CurrentTransaction is not null && Db.Set<T>().Local.All(e => e.Id != id))
            await Db.LockAsync($"{typeof(T).Name}:{id:N}", ct);
        return await base.FindAsync(id, ct);
    }
}

internal sealed class ProductRepository(HardwareHubDbContext db) : Repository<Product>(db), IProductRepository
{
    public async Task<IReadOnlyList<Product>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.ToList();
        return await Db.Products.Where(p => list.Contains(p.Id)).ToListAsync(ct);
    }

    public Task<bool> CodeExistsAsync(string code, CancellationToken ct) => Db.Products.AnyAsync(p => p.Code == code, ct);

    public async Task<string> NextCodeAsync(string prefix, CancellationToken ct)
    {
        var length = Category.PrefixLength + Category.SequenceLength;
        var codes = await Db.Products.Where(p => p.Code.StartsWith(prefix) && p.Code.Length == length).Select(p => p.Code).ToListAsync(ct);
        var last = codes.Select(c => int.TryParse(c[prefix.Length..], out var n) ? n : 0).DefaultIfEmpty(0).Max();
        if (last >= 9999) throw new DomainException($"Nhóm có đầu mã {prefix} đã dùng hết 9999 mã.");
        return prefix + (last + 1).ToString("D4");
    }
}

internal sealed class CustomerRepository(HardwareHubDbContext db) : Repository<Customer>(db), ICustomerRepository
{
    public async Task<Customer> GetWalkInAsync(CancellationToken ct) =>
        await Db.Customers.FirstOrDefaultAsync(c => c.IsWalkIn, ct)
        ?? throw new InvalidOperationException("Chưa khởi tạo khách lẻ.");

    public Task<bool> CodeExistsAsync(string code, CancellationToken ct) => Db.Customers.AnyAsync(c => c.Code == code, ct);
}

internal sealed class SupplierRepository(HardwareHubDbContext db) : Repository<Supplier>(db), ISupplierRepository
{
    public Task<bool> CodeExistsAsync(string code, CancellationToken ct) => Db.Suppliers.AnyAsync(s => s.Code == code, ct);
}

internal sealed class UserRepository(HardwareHubDbContext db) : Repository<User>(db), IUserRepository
{
    public Task<User?> FindByUsernameAsync(string username, CancellationToken ct)
    {
        var normalized = username.Trim().ToLowerInvariant();
        return Db.Users.FirstOrDefaultAsync(u => u.Username == normalized, ct);
    }

    public Task<bool> AnyAsync(CancellationToken ct) => Db.Users.AnyAsync(ct);
}

internal sealed class ShiftRepository(HardwareHubDbContext db) : ExclusiveRepository<Shift>(db), IShiftRepository
{
    public async Task<Shift?> GetOpenShiftAsync(Guid cashierId, CancellationToken ct)
    {
        if (Db.Shifts.Local.FirstOrDefault(s => s.CashierId == cashierId && s.Status == ShiftStatus.Open) is { } known) return known;
        // Khóa theo người: hai yêu cầu mở ca cùng lúc không được tạo ra hai ca
        if (Db.Database.CurrentTransaction is not null) await Db.LockAsync($"open-shift:{cashierId:N}", ct);
        // Trong lúc đợi khóa của ca, ca có thể vừa được kết toán
        return await GetOpenShiftIdAsync(cashierId, ct) is { } id && await FindAsync(id, ct) is { Status: ShiftStatus.Open } shift ? shift : null;
    }

    public async Task<Guid?> GetOpenShiftIdAsync(Guid cashierId, CancellationToken ct) =>
        await Db.Shifts.Where(s => s.CashierId == cashierId && s.Status == ShiftStatus.Open).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
}

/// <summary>
/// Tìm mã đơn đang mở trước rồi mới tải đơn: tải thẳng trong một câu thì SQL Server ước tính sai số đơn đang mở và đọc cả bảng.
/// </summary>
internal sealed class CounterOrderRepository(HardwareHubDbContext db) : Repository<CounterOrder>(db), ICounterOrderRepository
{
    public async Task<CounterOrder?> GetActiveAsync(Guid cashierId, CancellationToken ct)
    {
        await Db.LockAsync($"cart:{cashierId:N}", ct);
        var id = await Db.CounterOrders.Where(o => o.CashierId == cashierId && o.Status == CounterOrderStatus.Active)
            .OrderBy(o => o.CreatedAt).Select(o => (Guid?)o.Id).FirstOrDefaultAsync(ct);
        return id is null ? null : await Db.CounterOrders.FirstOrDefaultAsync(o => o.Id == id, ct);
    }

    public async Task<IReadOnlyList<CounterOrder>> GetOpenAsync(Guid cashierId, CancellationToken ct)
    {
        var ids = await Db.CounterOrders.Where(o => o.CashierId == cashierId && (o.Status == CounterOrderStatus.Active || o.Status == CounterOrderStatus.Held))
            .Select(o => o.Id).ToListAsync(ct);
        return ids.Count == 0 ? [] : await Db.CounterOrders.AsNoTracking().Where(o => ids.Contains(o.Id)).OrderBy(o => o.CreatedAt).ToListAsync(ct);
    }

    public void AddAction(CounterAction action) => Db.CounterActions.Add(action);
}

internal sealed class LoginSessionRepository(HardwareHubDbContext db) : ILoginSessionRepository
{
    public void Add(LoginSession session) => db.LoginSessions.Add(session);

    public Task<LoginSession?> FindAsync(string tokenHash, CancellationToken ct) =>
        db.LoginSessions.AsNoTracking().FirstOrDefaultAsync(s => s.TokenHash == tokenHash, ct);

    public Task EndAllAsync(Guid userId, Guid? exceptId, CancellationToken ct) =>
        db.LoginSessions.Where(s => s.UserId == userId && s.Id != exceptId).ExecuteDeleteAsync(ct);

    public Task EndAsync(Guid sessionId, CancellationToken ct) => db.LoginSessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync(ct);

    public Task DeleteExpiredAsync(DateTime now, CancellationToken ct) => db.LoginSessions.Where(s => s.ExpiresAt <= now).ExecuteDeleteAsync(ct);
}

internal sealed class DebtRepository(HardwareHubDbContext db) : Repository<DebtItem>(db), IDebtRepository
{
    public async Task<IReadOnlyList<DebtItem>> GetOpenItemsAsync(PartyType partyType, Guid partyId, CancellationToken ct) =>
        await Db.DebtItems
            .Where(d => d.PartyType == partyType && d.PartyId == partyId && !d.IsVoided && d.OriginalAmount != d.SettledAmount)
            .OrderBy(d => d.IncurredAt)
            .ToListAsync(ct);

    public Task<DebtItem?> FindBySourceAsync(Guid sourceDocumentId, CancellationToken ct) =>
        Db.DebtItems.FirstOrDefaultAsync(d => d.SourceDocumentId == sourceDocumentId, ct);

    public void AddPayment(DebtPayment payment) => Db.DebtPayments.Add(payment);
}

internal sealed class StockRepository(HardwareHubDbContext db) : IStockRepository
{
    public async Task<IReadOnlyDictionary<Guid, StockItem>> GetOrCreateAsync(IEnumerable<Guid> productIds, CancellationToken ct)
    {
        var ids = productIds.Distinct().ToList();
        var result = db.StockItems.Local.Where(s => ids.Contains(s.ProductId)).ToDictionary(s => s.ProductId);

        var missing = ids.Except(result.Keys).ToList();
        if (missing.Count > 0)
            foreach (var item in await db.StockItems.Where(s => missing.Contains(s.ProductId)).ToListAsync(ct))
                result[item.ProductId] = item;

        foreach (var id in ids.Except(result.Keys).ToList())
        {
            var item = StockItem.For(id);
            db.StockItems.Add(item);
            result[id] = item;
        }
        return result;
    }

    public void AddMovement(StockMovement movement) => db.StockMovements.Add(movement);

    public async Task<IReadOnlyList<StockMovement>> GetMovementsBySourceAsync(Guid sourceDocumentId, CancellationToken ct) =>
        await db.StockMovements.Where(m => m.SourceDocumentId == sourceDocumentId).ToListAsync(ct);
}
