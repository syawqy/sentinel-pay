using FluentAssertions;
using SentinelPay.Application.Common;
using Xunit;

namespace SentinelPay.IntegrationTests.Unit;

/// <summary>Unit tests for the request payload hasher used by idempotency conflict detection.</summary>
public sealed class RequestHasherTests
{
    [Fact]
    public void Hash_IsStableLowercaseHex()
    {
        var hash = RequestHasher.Hash("{\"amount\":10}");
        hash.Should().MatchRegex("^[0-9a-f]{64}$");
        RequestHasher.Hash("{\"amount\":10}").Should().Be(hash);
    }

    [Fact]
    public void Hash_DifferentPayloads_Differ()
    {
        RequestHasher.Hash("a").Should().NotBe(RequestHasher.Hash("b"));
    }
}