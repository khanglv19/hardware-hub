using HardwareHub.Application.Abstractions;
using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Common;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Application.Partners;

public sealed record CustomerDto(
    Guid Id, string Code, string Name, string? Phone, string? Address, PriceTier Tier,
    long CreditLimit, int? MaxDebtDays, bool IsActive, bool IsWalkIn, string? Note, long CurrentDebt);

public sealed record CustomerProjectDto(Guid Id, string Name, string? Address, bool IsClosed);

public sealed record SupplierDto(Guid Id, string Code, string Name, string? Phone, string? Address, string? Note, bool IsActive, long Payable);

public interface IPartnerReadService
{
    Task<IReadOnlyList<CustomerDto>> SearchCustomersAsync(string[] terms, bool includeInactive, int take, CancellationToken ct);
    Task<CustomerDto?> GetCustomerAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<CustomerProjectDto>> GetProjectsAsync(Guid customerId, CancellationToken ct);
    Task<IReadOnlyList<SupplierDto>> SearchSuppliersAsync(string[] terms, bool includeInactive, int take, CancellationToken ct);
}

public sealed record SearchCustomersQuery(string Text, bool IncludeInactive = false, int Take = 100) : IQuery<IReadOnlyList<CustomerDto>>;

internal sealed class SearchCustomersHandler(IPartnerReadService reader) : IQueryHandler<SearchCustomersQuery, IReadOnlyList<CustomerDto>>
{
    public Task<IReadOnlyList<CustomerDto>> HandleAsync(SearchCustomersQuery q, CancellationToken ct) =>
        reader.SearchCustomersAsync(Terms(q.Text), q.IncludeInactive, Math.Clamp(q.Take, 1, 500), ct);

    internal static string[] Terms(string text) =>
        TextNormalizer.ToSearchKey(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
}

public sealed record GetCustomerQuery(Guid Id) : IQuery<CustomerDto?>;

internal sealed class GetCustomerHandler(IPartnerReadService reader) : IQueryHandler<GetCustomerQuery, CustomerDto?>
{
    public Task<CustomerDto?> HandleAsync(GetCustomerQuery q, CancellationToken ct) => reader.GetCustomerAsync(q.Id, ct);
}

public sealed record GetCustomerProjectsQuery(Guid CustomerId) : IQuery<IReadOnlyList<CustomerProjectDto>>;

internal sealed class GetCustomerProjectsHandler(IPartnerReadService reader) : IQueryHandler<GetCustomerProjectsQuery, IReadOnlyList<CustomerProjectDto>>
{
    public Task<IReadOnlyList<CustomerProjectDto>> HandleAsync(GetCustomerProjectsQuery q, CancellationToken ct) => reader.GetProjectsAsync(q.CustomerId, ct);
}

/// <summary>Thêm mới (Id null) hoặc sửa khách. Bỏ trống mã thì tự cấp KH0001...</summary>
public sealed record SaveCustomerCommand(
    Guid? Id, string? Code, string Name, string? Phone, string? Address, PriceTier Tier,
    long CreditLimit, int? MaxDebtDays, string? Note, bool IsActive = true) : ICommand<Guid>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.ManageCustomers;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) yield return "Chưa nhập tên khách.";
        if (CreditLimit < 0) yield return "Hạn mức nợ không được âm.";
    }
}

internal sealed class SaveCustomerHandler(ICustomerRepository customers, IDocumentNumberGenerator numbers, ICurrentUser user)
    : ICommandHandler<SaveCustomerCommand, Guid>
{
    public async Task<Guid> HandleAsync(SaveCustomerCommand cmd, CancellationToken ct)
    {
        Customer customer;
        if (cmd.Id is { } id)
        {
            customer = await customers.FindAsync(id, ct) ?? throw new NotFoundException("khách hàng", id);
            customer.UpdateContact(cmd.Name, cmd.Phone, cmd.Address, cmd.Note);
        }
        else
        {
            var code = string.IsNullOrWhiteSpace(cmd.Code) ? await numbers.NextCodeAsync("KH", 4, ct) : cmd.Code;
            if (await customers.CodeExistsAsync(code.Trim().ToUpperInvariant(), ct)) throw new DomainException($"Mã khách {code} đã tồn tại.");
            customer = Customer.Create(code, cmd.Name, cmd.Tier, cmd.Phone, cmd.Address);
            customer.UpdateContact(cmd.Name, cmd.Phone, cmd.Address, cmd.Note);
            customers.Add(customer);
        }

        if (customer.IsWalkIn) return customer.Id;

        customer.ChangeTier(cmd.Tier);
        var termsChanged = customer.CreditLimit.Amount != cmd.CreditLimit || customer.MaxDebtDays != cmd.MaxDebtDays;
        if (termsChanged)
        {
            // Đặt hạn mức nợ là quyết định về tiền: chỉ quản lý/chủ.
            if (!user.Can(Permission.ApproveOverCreditLimit) && !user.Can(Permission.ManageProducts))
                throw new ForbiddenException("Chỉ chủ hoặc quản lý được đặt hạn mức nợ.");
            customer.SetCreditTerms(new Money(cmd.CreditLimit), cmd.MaxDebtDays);
        }
        if (!cmd.IsActive && customer.IsActive) customer.Deactivate();
        if (cmd.IsActive && !customer.IsActive) customer.Reactivate();
        return customer.Id;
    }
}

/// <summary>
/// Thêm nhanh khách tại quầy: chỉ tên và số điện thoại. Hạn mức nợ bằng 0 nên chưa mua nợ được, kể cả khi có người duyệt,
/// cho tới khi quản trị đặt hạn mức.
/// </summary>
public sealed record QuickAddCustomerCommand(string Name, string Phone) : ICommand<Guid>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.SellAtCounter;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) yield return "Chưa nhập tên khách.";
        if (string.IsNullOrWhiteSpace(Phone)) yield return "Chưa nhập số điện thoại.";
    }
}

internal sealed class QuickAddCustomerHandler(ICustomerRepository customers, IDocumentNumberGenerator numbers) : ICommandHandler<QuickAddCustomerCommand, Guid>
{
    public async Task<Guid> HandleAsync(QuickAddCustomerCommand cmd, CancellationToken ct)
    {
        var customer = Customer.Create(await numbers.NextCodeAsync("KH", 4, ct), cmd.Name, PriceTier.Retail, cmd.Phone);
        customers.Add(customer);
        return customer.Id;
    }
}

public sealed record AddCustomerProjectCommand(Guid CustomerId, string Name, string? Address) : ICommand<Guid>, IRequirePermission
{
    public Permission RequiredPermission => Permission.ManageCustomers;
}

internal sealed class AddCustomerProjectHandler(ICustomerRepository customers) : ICommandHandler<AddCustomerProjectCommand, Guid>
{
    public async Task<Guid> HandleAsync(AddCustomerProjectCommand cmd, CancellationToken ct)
    {
        var customer = await customers.FindAsync(cmd.CustomerId, ct) ?? throw new NotFoundException("khách hàng", cmd.CustomerId);
        return customer.AddProject(cmd.Name, cmd.Address).Id;
    }
}

public sealed record SearchSuppliersQuery(string Text, bool IncludeInactive = false, int Take = 100) : IQuery<IReadOnlyList<SupplierDto>>;

internal sealed class SearchSuppliersHandler(IPartnerReadService reader) : IQueryHandler<SearchSuppliersQuery, IReadOnlyList<SupplierDto>>
{
    public Task<IReadOnlyList<SupplierDto>> HandleAsync(SearchSuppliersQuery q, CancellationToken ct) =>
        reader.SearchSuppliersAsync(SearchCustomersHandler.Terms(q.Text), q.IncludeInactive, Math.Clamp(q.Take, 1, 500), ct);
}

public sealed record SaveSupplierCommand(Guid? Id, string? Code, string Name, string? Phone, string? Address, string? Note, bool IsActive = true)
    : ICommand<Guid>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.ManageSuppliers;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) yield return "Chưa nhập tên nhà cung cấp.";
    }
}

internal sealed class SaveSupplierHandler(ISupplierRepository suppliers, IDocumentNumberGenerator numbers) : ICommandHandler<SaveSupplierCommand, Guid>
{
    public async Task<Guid> HandleAsync(SaveSupplierCommand cmd, CancellationToken ct)
    {
        Supplier supplier;
        if (cmd.Id is { } id)
        {
            supplier = await suppliers.FindAsync(id, ct) ?? throw new NotFoundException("nhà cung cấp", id);
        }
        else
        {
            var code = string.IsNullOrWhiteSpace(cmd.Code) ? await numbers.NextCodeAsync("NCC", 3, ct) : cmd.Code;
            if (await suppliers.CodeExistsAsync(code.Trim().ToUpperInvariant(), ct)) throw new DomainException($"Mã NCC {code} đã tồn tại.");
            supplier = Supplier.Create(code, cmd.Name, cmd.Phone, cmd.Address);
            suppliers.Add(supplier);
        }
        supplier.UpdateContact(cmd.Name, cmd.Phone, cmd.Address, cmd.Note);
        if (!cmd.IsActive) supplier.Deactivate(); else supplier.Reactivate();
        return supplier.Id;
    }
}
