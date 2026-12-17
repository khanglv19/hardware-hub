namespace HardwareHub.Domain.Common;

internal static class Guard
{
    public static string NotBlank(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new DomainException($"{fieldName} không được để trống.");
        return value.Trim();
    }

    public static Quantity Positive(Quantity value, string fieldName)
    {
        if (!value.IsPositive) throw new DomainException($"{fieldName} phải lớn hơn 0.");
        return value;
    }

    public static Money NotNegative(Money value, string fieldName)
    {
        if (value.IsNegative) throw new DomainException($"{fieldName} không được âm.");
        return value;
    }
}
