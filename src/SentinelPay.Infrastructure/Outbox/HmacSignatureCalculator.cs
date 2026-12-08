using System.Security.Cryptography;
using System.Text;

namespace SentinelPay.Infrastructure.Outbox;

/// <summary>
/// HMAC-SHA256 signatures for webhook payloads. The signature is lowercase hex over the
/// exact delivered payload bytes, keyed with the endpoint's shared secret.
/// </summary>
public static class HmacSignatureCalculator
{
    public const string HeaderName = "X-Signature";

    public static string Sign(string secret, string payload) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

    public static bool Verify(string secret, string payload, string signature)
    {
        if (string.IsNullOrEmpty(signature))
        {
            return false;
        }

        byte[] provided;
        try
        {
            provided = Convert.FromHexString(signature);
        }
        catch (FormatException)
        {
            return false;
        }

        var expected = Convert.FromHexString(Sign(secret, payload));
        return provided.Length == expected.Length && CryptographicOperations.FixedTimeEquals(provided, expected);
    }
}