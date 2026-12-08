using System.Security.Cryptography;
using System.Text;

namespace SentinelPay.Application.Common;

/// <summary>Stable SHA-256 hash (lowercase hex) of a request payload, used to detect
/// idempotency-key reuse with a different body.</summary>
public static class RequestHasher
{
    public static string Hash(string payload)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}