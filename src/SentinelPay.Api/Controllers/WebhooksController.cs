using Microsoft.AspNetCore.Mvc;
using SentinelPay.Application.Webhooks;

namespace SentinelPay.Api.Controllers;

[ApiController]
[Route("api/webhooks")]
public sealed class WebhooksController(RegisterWebhookUseCase registerWebhook, ListWebhooksUseCase listWebhooks) : ControllerBase
{
    /// <summary>Registers a webhook endpoint. It starts receiving events from the next payment on.</summary>
    [HttpPost]
    public async Task<IActionResult> RegisterWebhook(RegisterWebhookRequest request, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, await registerWebhook.ExecuteAsync(request, cancellationToken));

    [HttpGet]
    public async Task<IActionResult> ListWebhooks(CancellationToken cancellationToken) =>
        Ok(await listWebhooks.ExecuteAsync(cancellationToken));
}