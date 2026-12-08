using System.Net;
using FluentAssertions;
using Xunit;

namespace SentinelPay.IntegrationTests.E2E;

/// <summary>
/// The built-in dashboard (vanilla-JS frontend in wwwroot) is served at the
/// root of the deployed app. Gated by E2E_BASE_URL like <see cref="E2EFlowTests"/>.
/// </summary>
public sealed class E2EDashboardTests
{
    private static readonly string? BaseUrl = Environment.GetEnvironmentVariable("E2E_BASE_URL");

    [Fact]
    public async Task DashboardIsServedAtRoot()
    {
        if (BaseUrl is null)
        {
            return; // Offline: skipped.
        }

        using var http = new HttpClient { BaseAddress = new Uri(BaseUrl), Timeout = TimeSpan.FromSeconds(30) };

        var index = await http.GetStringAsync("/");
        index.Should().Contain("SentinelPay");
        index.Should().Contain("/app.js");

        var script = await http.GetAsync("/app.js");
        script.StatusCode.Should().Be(HttpStatusCode.OK);

        var info = await http.GetStringAsync("/api/info");
        info.Should().Contain("SentinelPay");
    }
}