using HardwareHub.Domain.Common;

namespace HardwareHub.Application.Abstractions;

internal static class SearchTerms
{
    /// <summary>Tách chuỗi tìm kiếm thành các từ không dấu, viết thường ("Thép phi 10" → thep, phi, 10).</summary>
    public static string[] Split(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : TextNormalizer.ToSearchKey(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
