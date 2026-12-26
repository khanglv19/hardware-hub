using HardwareHub.Application.Abstractions.Messaging;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Behaviors;
using HardwareHub.Domain.Identity;

namespace HardwareHub.Application.Settings;

/// <summary>
/// Cài đặt cửa hàng lưu trong cơ sở dữ liệu. API và app là hai tiến trình khác nhau nên mỗi thao tác đọc lại từ đây,
/// không giữ bản sao trong bộ nhớ. Chưa lưu lần nào thì trả về giá trị mặc định trong file cấu hình.
/// </summary>
public interface IStoreSettings
{
    Task<StoreOptions> GetStoreAsync(CancellationToken ct);
    Task<BackupOptions> GetBackupAsync(CancellationToken ct);
    Task<bool> IsSavedAsync(CancellationToken ct);
    Task SaveAsync(StoreOptions store, BackupOptions backup, CancellationToken ct);
}

public sealed record StoreSettingsDto(StoreOptions Store, BackupOptions Backup);

public sealed record GetStoreSettingsQuery : IQuery<StoreSettingsDto>;

internal sealed class GetStoreSettingsHandler(IStoreSettings settings) : IQueryHandler<GetStoreSettingsQuery, StoreSettingsDto>
{
    public async Task<StoreSettingsDto> HandleAsync(GetStoreSettingsQuery query, CancellationToken ct) =>
        new(await settings.GetStoreAsync(ct), await settings.GetBackupAsync(ct));
}

public sealed record SaveStoreSettingsCommand(StoreOptions Store, BackupOptions Backup) : ICommand<Unit>, IRequirePermission, IValidatable
{
    public Permission RequiredPermission => Permission.ManageSettings;

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Store.Name)) yield return "Chưa nhập tên cửa hàng.";
        if (Store.RoundingUnit < 1 || Store.PriceUnitAbove < 1 || Store.PriceUnitBelow < 1) yield return "Mức làm tròn phải từ 1đ trở lên.";
        if (Store.CashFloat < 0) yield return "Tiền dự phòng không được âm.";
        if (Store.DefaultCustomerDebtDays < 0) yield return "Số ngày nợ không được âm.";
        if (Store.FlagVarianceAmount < 1 || Store.FlagRemovalCount < 1 || Store.FlagQuickReturnMinutes < 1) yield return "Mức đánh dấu ca phải lớn hơn 0.";
        if (string.IsNullOrWhiteSpace(Backup.Folder)) yield return "Chưa nhập thư mục sao lưu.";
        if (Backup.KeepDays < 1 || Backup.IntervalHours < 1) yield return "Chu kỳ và số ngày giữ bản sao lưu phải từ 1 trở lên.";
    }
}

internal sealed class SaveStoreSettingsHandler(IStoreSettings settings) : ICommandHandler<SaveStoreSettingsCommand, Unit>
{
    public async Task<Unit> HandleAsync(SaveStoreSettingsCommand cmd, CancellationToken ct)
    {
        await settings.SaveAsync(cmd.Store, cmd.Backup, ct);
        return Unit.Value;
    }
}
