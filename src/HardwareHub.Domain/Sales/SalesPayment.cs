using HardwareHub.Domain.Common;

namespace HardwareHub.Domain.Sales;

public sealed class SalesPayment : Entity
{
    public PaymentMethod Method { get; private set; }
    public Money Amount { get; private set; }

    private SalesPayment() { }

    internal static SalesPayment Create(PaymentMethod method, Money amount)
    {
        if (!amount.IsPositive) throw new DomainException("Số tiền thanh toán phải lớn hơn 0.");
        return new SalesPayment { Method = method, Amount = amount };
    }
}

public sealed record PaymentInput(PaymentMethod Method, Money Amount);
