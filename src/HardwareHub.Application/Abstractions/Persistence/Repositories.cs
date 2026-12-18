using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Catalog;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Partners;

namespace HardwareHub.Application.Abstractions.Persistence;

/// <summary>Kho chứa aggregate: chỉ tải/thêm nguyên aggregate, không lộ IQueryable ra ngoài.</summary>
public interface IRepository<T> where T : AggregateRoot
{
    Task<T?> FindAsync(Guid id, CancellationToken ct);
    void Add(T aggregate);
}

public interface IProductRepository : IRepository<Product>
{
    Task<IReadOnlyList<Product>> GetManyAsync(IEnumerable<Guid> ids, CancellationToken ct);
    Task<bool> CodeExistsAsync(string code, CancellationToken ct);
    /// <summary>Mã 6 số tiếp theo của nhóm có đầu mã <paramref name="prefix"/>: số thứ tự lớn nhất đang dùng + 1.</summary>
    Task<string> NextCodeAsync(string prefix, CancellationToken ct);
}

public interface ICustomerRepository : IRepository<Customer>
{
    Task<Customer> GetWalkInAsync(CancellationToken ct);
    Task<bool> CodeExistsAsync(string code, CancellationToken ct);
}

public interface ISupplierRepository : IRepository<Supplier>
{
    Task<bool> CodeExistsAsync(string code, CancellationToken ct);
}

public interface IUserRepository : IRepository<User>
{
    Task<User?> FindByUsernameAsync(string username, CancellationToken ct);
    Task<bool> AnyAsync(CancellationToken ct);
}

public interface IStockRepository
{
    /// <summary>Lấy số dư tồn của các mặt hàng, tạo mới nếu chưa có (mặt hàng chưa từng nhập).</summary>
    Task<IReadOnlyDictionary<Guid, StockItem>> GetOrCreateAsync(IEnumerable<Guid> productIds, CancellationToken ct);
    void AddMovement(StockMovement movement);
    Task<IReadOnlyList<StockMovement>> GetMovementsBySourceAsync(Guid sourceDocumentId, CancellationToken ct);
}

public interface IDebtRepository : IRepository<DebtItem>
{
    Task<IReadOnlyList<DebtItem>> GetOpenItemsAsync(PartyType partyType, Guid partyId, CancellationToken ct);
    Task<DebtItem?> FindBySourceAsync(Guid sourceDocumentId, CancellationToken ct);
    void AddPayment(DebtPayment payment);
}

public interface IShiftRepository : IRepository<Shift>
{
    Task<Shift?> GetOpenShiftAsync(Guid cashierId, CancellationToken ct);
}

/// <summary>
/// Đơn vị công việc: lưu mọi thay đổi trong một transaction, kèm phát domain event
/// cho đến khi không còn event nào (sự kiện có thể sinh sự kiện mới).
/// </summary>
public interface IUnitOfWork
{
    Task<TResult> ExecuteInTransactionAsync<TResult>(Func<Task<TResult>> work, CancellationToken ct);
}
