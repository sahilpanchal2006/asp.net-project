using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace GrowSaleProducts.Services;

public sealed class PasswordResetOtpStore(IMemoryCache cache)
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);
    private const int MaxAttempts = 10;

    public string Create(string email)
    {
        var normalized = email.Trim().ToUpperInvariant();
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        cache.Set(Key(normalized), new Entry(Hash(code), 0), CodeLifetime);
        return code;
    }

    public bool Verify(string email, string code)
    {
        var key = Key(email.Trim().ToUpperInvariant());
        if (!cache.TryGetValue<Entry>(key, out var entry) || entry is null || entry.Attempts >= MaxAttempts)
            return false;

        var candidate = Hash(code.Trim());
        var valid = CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(entry.Hash), Convert.FromHexString(candidate));
        if (valid) cache.Remove(key);
        else cache.Set(key, entry with { Attempts = entry.Attempts + 1 }, CodeLifetime);
        return valid;
    }

    private static string Key(string email) => $"reset-otp:{email}";
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private sealed record Entry(string Hash, int Attempts);
}
