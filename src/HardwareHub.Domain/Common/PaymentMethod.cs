namespace HardwareHub.Domain.Common;

public enum PaymentMethod
{
    Cash = 1,
    BankTransfer = 2,
    MoMo = 3,
    ZaloPay = 4,
}

public static class PaymentMethods
{
    /// <summary>Tiền mặt đi vào két; các hình thức còn lại là tiền vào tài khoản/ví (không có trong két).</summary>
    public static bool IsCash(this PaymentMethod method) => method == PaymentMethod.Cash;

    public static string DisplayName(this PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Tiền mặt",
        PaymentMethod.BankTransfer => "Chuyển khoản",
        PaymentMethod.MoMo => "MoMo",
        PaymentMethod.ZaloPay => "ZaloPay",
        _ => method.ToString(),
    };
}
