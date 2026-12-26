using HardwareHub.Application.Abstractions.Persistence;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Common;

namespace HardwareHub.Application.Cash;

/// <summary>
/// Khoản tiền do quản trị ghi trên web: người ghi không đứng ở quầy nên phải nói rõ tiền mặt qua két của ca nào hay qua nguồn khác.
/// Chuyển khoản không bao giờ qua két.
/// </summary>
internal static class DrawerCash
{
    public static IEnumerable<string> Validate(bool isCash, MoneySource? source, Guid? shiftId)
    {
        if (isCash && source is null) yield return "Chọn tiền mặt qua két của ca nào hay qua nguồn khác.";
        if (source == MoneySource.Drawer && shiftId is null) yield return "Chọn ca có két thu hoặc chi tiền.";
        if (!isCash && source == MoneySource.Drawer) yield return "Chỉ tiền mặt mới qua két.";
    }

    /// <summary>Ca có két được chọn; null khi tiền không qua két.</summary>
    public static async Task<Guid?> FindShiftAsync(this IShiftRepository shifts, MoneySource? source, Guid? shiftId, CancellationToken ct) =>
        source == MoneySource.Drawer ? (await shifts.GetOpenDrawerAsync(shiftId!.Value, ct)).Id : null;

    public static async Task<Shift> GetOpenDrawerAsync(this IShiftRepository shifts, Guid shiftId, CancellationToken ct) =>
        await shifts.FindAsync(shiftId, ct) is { Status: ShiftStatus.Open } shift ? shift
            : throw new DomainException("Ca vừa chọn đã kết toán. Hãy chọn ca khác hoặc nguồn tiền khác.");
}
