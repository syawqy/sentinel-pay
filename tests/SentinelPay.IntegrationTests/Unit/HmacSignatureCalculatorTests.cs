using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using SentinelPay.Infrastructure.Outbox;
using Xunit;

namespace SentinelPay.IntegrationTests.Unit;

/// <summary>Unit tests for the HMAC signature calculator (no infrastructure needed).</summary>
public sealed class HmacSignatureCalculatorTests
{
    [Fact]
    public void Sign_ProducesLowercaseHexHmacSha256()
    {
        var signature = HmacSignatureCalculator.Sign("secret", "payload");
        signature.Should().MatchRegex("^[0-9a-f]{64}$");
    }

    [Fact]
    public void Sign_MatchesAnIndependentImplementation()
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("s3cr3t"));
        var expected = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes("the payload"))).ToLowerInvariant();
        HmacSignatureCalculator.Sign("s3cr3t", "the payload").Should().Be(expected);
    }

    [Fact]
    public void Verify_AcceptsValidAndRejectsAnythingElse()
    {
        var signature = HmacSignatureCalculator.Sign("shared", "data");
        HmacSignatureCalculator.Verify("shared", "data", signature).Should().BeTrue();
        HmacSignatureCalculator.Verify("other", "data", signature).Should().BeFalse();
        HmacSignatureCalculator.Verify("shared", "other-data", signature).Should().BeFalse();
        HmacSignatureCalculator.Verify("shared", "data", "not-hex").Should().BeFalse();
        HmacSignatureCalculator.Verify("shared", "data", "").Should().BeFalse();
    }
}