using Microsoft.AspNetCore.Mvc;
using SentinelPay.Application.Outbox;

namespace SentinelPay.Api.Controllers;

[ApiController]
[Route("api/outbox")]
public sealed class OutboxController(GetOutboxMessagesUseCase getOutboxMessages) : ControllerBase
{
    /// <summary>The delivery log: outbox rows with status (Pending / Delivered / DeadLetter), attempts and last error.</summary>
    [HttpGet]
    public async Task<IActionResult> ListOutboxMessages([FromQuery] int limit = 100, CancellationToken cancellationToken = default) =>
        Ok(await getOutboxMessages.ExecuteAsync(limit, cancellationToken));
}