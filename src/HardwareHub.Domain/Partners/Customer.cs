using HardwareHub.Domain.Common;
using HardwareHub.Domain.Pricing;

namespace HardwareHub.Domain.Partners;

/// <summary>Khách hàng. Có một khách đặc biệt "Khách lẻ" (IsWalkIn) không được ghi nợ.</summary>
public sealed class Customer : AggregateRoot
{
    private readonly List<CustomerProject> _projects = [];

    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string? Phone { get; private set; }
    public string? Address { get; private set; }
    public PriceTier Tier { get; private set; }
    /// <summary>Hạn mức nợ; Zero = không cho ghi nợ.</summary>
    public Money CreditLimit { get; private set; }
    /// <summary>Số ngày nợ tối đa trước khi bị coi là quá hạn; null = không giới hạn.</summary>
    public int? MaxDebtDays { get; private set; }
    public bool IsWalkIn { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string? Note { get; private set; }
    public string SearchKey { get; private set; } = null!;

    public IReadOnlyList<CustomerProject> Projects => _projects;

    public bool CanBuyOnCredit => !IsWalkIn && CreditLimit.IsPositive;

    private Customer() { }

    public static Customer Create(string code, string name, PriceTier tier, string? phone = null, string? address = null)
    {
        var customer = new Customer
        {
            Code = Guard.NotBlank(code, "Mã khách").ToUpperInvariant(),
            Name = Guard.NotBlank(name, "Tên khách"),
            Tier = tier,
            Phone = phone?.Trim(),
            Address = address?.Trim(),
            CreditLimit = Money.Zero,
        };
        customer.RefreshSearchKey();
        return customer;
    }

    public static Customer CreateWalkIn() =>
        new() { Code = "KHACHLE", Name = "Khách lẻ", Tier = PriceTier.Retail, IsWalkIn = true, SearchKey = "khachle khach le" };

    public void UpdateContact(string name, string? phone, string? address, string? note)
    {
        Name = Guard.NotBlank(name, "Tên khách");
        Phone = phone?.Trim();
        Address = address?.Trim();
        Note = note?.Trim();
        RefreshSearchKey();
    }

    public void ChangeTier(PriceTier tier)
    {
        if (IsWalkIn && tier != PriceTier.Retail) throw new DomainException("Khách lẻ chỉ dùng giá lẻ.");
        Tier = tier;
    }

    public void SetCreditTerms(Money creditLimit, int? maxDebtDays)
    {
        if (IsWalkIn) throw new DomainException("Không đặt hạn mức nợ cho khách lẻ.");
        if (maxDebtDays is < 0) throw new DomainException("Số ngày nợ không được âm.");
        CreditLimit = Guard.NotNegative(creditLimit, "Hạn mức nợ");
        MaxDebtDays = maxDebtDays;
    }

    public CustomerProject AddProject(string name, string? address)
    {
        var project = CustomerProject.Create(name, address);
        _projects.Add(project);
        return project;
    }

    public void Deactivate()
    {
        if (IsWalkIn) throw new DomainException("Không thể ngưng khách lẻ.");
        IsActive = false;
    }

    public void Reactivate() => IsActive = true;

    private void RefreshSearchKey() => SearchKey = TextNormalizer.ToSearchKey(Code, Name, Phone);
}

/// <summary>Công trình của khách (nhà ông A đường X) để đối chiếu công nợ theo công trình.</summary>
public sealed class CustomerProject : Entity
{
    public string Name { get; private set; } = null!;
    public string? Address { get; private set; }
    public bool IsClosed { get; private set; }

    private CustomerProject() { }

    internal static CustomerProject Create(string name, string? address) =>
        new() { Name = Guard.NotBlank(name, "Tên công trình"), Address = address?.Trim() };

    public void Close() => IsClosed = true;
}
