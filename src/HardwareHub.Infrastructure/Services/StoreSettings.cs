using System.Text.Json;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Application.Settings;
using HardwareHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HardwareHub.Infrastructure.Services;

/// <summary>Đọc cài đặt từ CSDL, nhớ lại trong phạm vi một thao tác (một DI scope).</summary>
internal sealed class StoreSettings(HardwareHubDbContext db, StoreOptions storeDefaults, BackupOptions backupDefaults) : IStoreSettings
{
    private Dictionary<string, string>? _values;

    public Task<StoreOptions> GetStoreAsync(CancellationToken ct) => ReadAsync(StoreOptions.Section, storeDefaults, ct);
    public Task<BackupOptions> GetBackupAsync(CancellationToken ct) => ReadAsync(BackupOptions.Section, backupDefaults, ct);
    public async Task<bool> IsSavedAsync(CancellationToken ct) => (await LoadAsync(ct)).ContainsKey(StoreOptions.Section);

    public async Task SaveAsync(StoreOptions store, BackupOptions backup, CancellationToken ct)
    {
        await WriteAsync(StoreOptions.Section, store, ct);
        await WriteAsync(BackupOptions.Section, backup, ct);
        _values = null;
    }

    private async Task<T> ReadAsync<T>(string name, T fallback, CancellationToken ct) =>
        (await LoadAsync(ct)).TryGetValue(name, out var json) ? JsonSerializer.Deserialize<T>(json) ?? fallback : fallback;

    private async Task<Dictionary<string, string>> LoadAsync(CancellationToken ct) =>
        _values ??= await db.Settings.AsNoTracking().ToDictionaryAsync(s => s.Name, s => s.Value, ct);

    private async Task WriteAsync<T>(string name, T value, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(value);
        if (await db.Settings.FindAsync([name], ct) is { } entry) entry.Value = json;
        else db.Settings.Add(new SettingEntry { Name = name, Value = json });
    }
}
