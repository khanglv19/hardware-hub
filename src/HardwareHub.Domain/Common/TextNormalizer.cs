using System.Globalization;
using System.Text;

namespace HardwareHub.Domain.Common;

/// <summary>Chuẩn hóa chuỗi để tìm kiếm không dấu: "Ống Bình Minh phi 21" → "ong binh minh phi 21".</summary>
public static class TextNormalizer
{
    public static string ToSearchKey(params string?[] parts)
    {
        var joined = string.Join(' ', parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        var decomposed = joined.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasSpace = false;

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;

            var c = ch switch { 'đ' or 'Đ' => 'd', _ => char.ToLowerInvariant(ch) };
            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace && sb.Length > 0) sb.Append(' ');
                lastWasSpace = true;
                continue;
            }
            sb.Append(c);
            lastWasSpace = false;
        }

        return sb.ToString().TrimEnd();
    }
}
