using System.Security.Cryptography;
using HardwareHub.Application.Abstractions.Services;
using HardwareHub.Domain.Common;

namespace HardwareHub.Infrastructure.Services;

/// <summary>Giờ Việt Nam (UTC+7) bất kể múi giờ cài trên máy.</summary>
internal sealed class VietnamClock : IClock
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
    public DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone);
}

/// <summary>
/// Băm mật khẩu bằng Argon2id (khuyến nghị hiện nay của OWASP và RFC 9106): 64 MiB bộ nhớ, 3 vòng, 4 luồng, salt ngẫu nhiên 16 byte.
/// Lưu theo định dạng chuẩn PHC: <c>$argon2id$v=19$m=65536,t=3,p=4$salt$hash</c> (base64 không đệm).
/// Vẫn kiểm tra được mã băm cũ PBKDF2-SHA256 (<c>v1.{vòng}.{salt}.{hash}</c>); mã cũ được băm lại khi đăng nhập đúng.
/// </summary>
internal sealed class Argon2idPasswordHasher : IPasswordHasher
{
    private const int MemoryKib = 64 * 1024;
    private const int Iterations = 3;
    private const int Parallelism = 4;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const string Prefix = "$argon2id$v=19$";

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Argon2id(password, salt, MemoryKib, Iterations, Parallelism, HashBytes);
        return $"{Prefix}m={MemoryKib},t={Iterations},p={Parallelism}${B64(salt)}${B64(hash)}";
    }

    public bool Verify(string password, string stored)
    {
        if (stored.StartsWith("v1.", StringComparison.Ordinal)) return VerifyLegacyPbkdf2(password, stored);
        if (!TryParse(stored, out var m, out var t, out var p, out var salt, out var expected)) return false;
        var actual = Argon2id(password, salt, m, t, p, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public bool NeedsRehash(string stored) =>
        !TryParse(stored, out var m, out var t, out var p, out _, out _) || m < MemoryKib || t < Iterations || p < Parallelism;

    private static byte[] Argon2id(string password, byte[] salt, int memoryKib, int iterations, int parallelism, int length)
    {
        using var argon = new Konscious.Security.Cryptography.Argon2id(System.Text.Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memoryKib,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        return argon.GetBytes(length);
    }

    private static bool TryParse(string stored, out int m, out int t, out int p, out byte[] salt, out byte[] hash)
    {
        m = t = p = 0;
        salt = hash = [];
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        var parts = stored[Prefix.Length..].Split('$');
        if (parts.Length != 3) return false;
        foreach (var kv in parts[0].Split(','))
        {
            var pair = kv.Split('=');
            if (pair.Length != 2 || !int.TryParse(pair[1], out var v)) return false;
            switch (pair[0]) { case "m": m = v; break; case "t": t = v; break; case "p": p = v; break; default: return false; }
        }
        try { salt = FromB64(parts[1]); hash = FromB64(parts[2]); }
        catch (FormatException) { return false; }
        return m > 0 && t > 0 && p > 0 && salt.Length > 0 && hash.Length > 0;
    }

    private static bool VerifyLegacyPbkdf2(string password, string stored)
    {
        var parts = stored.Split('.');
        if (parts.Length != 4 || !int.TryParse(parts[1], out var iterations)) return false;
        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=');

    private static byte[] FromB64(string s) => Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
}
