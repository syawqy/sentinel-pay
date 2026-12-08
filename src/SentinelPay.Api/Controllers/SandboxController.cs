using System.Text;
using Microsoft.AspNetCore.Mvc;
using SentinelPay.Api.Common;
using SentinelPay.Infrastructure.Outbox;

namespace SentinelPay.Api.Controllers;

/// <summary>
/// Built-in sandbox webhook receiver for demos and the E2E flow: records every delivery and
/// verifies the HMAC signature against the configured sandbox secret (<c>Sandbox:Secret</c>).
/// </summary>
[Route("sandbox/webhook")]
public sealed class SandboxController(SandboxDeliveryLog log, IConfiguration configuration) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(cancellationToken);
        var signature = Request.Headers[HmacSignatureCalculator.HeaderName].ToString();
        var secret = configuration["Sandbox:Secret"] ?? "sentinel-sandbox-secret";
        var signatureValid = HmacSignatureCalculator.Verify(secret, body, signature);

        log.Add(new SandboxDelivery(DateTime.UtcNow, body, signature, signatureValid, Request.ContentType));
        return Ok(new { ok = true, signatureValid });
    }

    [HttpGet("deliveries")]
    public IActionResult GetDeliveries([FromQuery] int count = 20) => Ok(log.Recent(count));
}