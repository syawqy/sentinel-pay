using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using SentinelPay.Api.Common;
using SentinelPay.Application.Common;
using SentinelPay.Application.Payments;

namespace SentinelPay.Api.Controllers;

[ApiController]
[Route("api/payments")]
public sealed class PaymentsController(
    CreatePaymentUseCase createPayment,
    GetPaymentUseCase getPayment,
    ListPaymentsUseCase listPayments) : ControllerBase
{
    /// <summary>
    /// Creates a payment. Requires the <c>Idempotency-Key</c> header; retrying with the same
    /// key (and the same payload) replays the original response instead of booking twice.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CreatePayment(CreatePaymentRequest request, CancellationToken cancellationToken)
    {
        var idempotencyKey = Request.Headers[IdempotencyMiddleware.HeaderName].ToString();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return Problem(detail: $"The '{IdempotencyMiddleware.HeaderName}' header is required.", statusCode: StatusCodes.Status400BadRequest);
        }

        var requestHash = HttpContext.Items[IdempotencyMiddleware.RequestHashItemKey] as string
            ?? RequestHasher.Hash(JsonSerializer.Serialize(request));

        var response = await createPayment.ExecuteAsync(request, idempotencyKey, requestHash, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, response);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetPayment(Guid id, CancellationToken cancellationToken) =>
        Ok(await getPayment.ExecuteAsync(id, cancellationToken));

    [HttpGet]
    public async Task<IActionResult> ListPayments([FromQuery] int limit = 50, CancellationToken cancellationToken = default) =>
        Ok(await listPayments.ExecuteAsync(limit, cancellationToken));
}