using SentinelPay.Application.Abstractions;
using SentinelPay.Application.Common;

namespace SentinelPay.Application.Payments;

/// <summary>Reads one payment by id.</summary>
public sealed class GetPaymentUseCase(IPaymentRepository payments)
{
    public async Task<PaymentResponse> ExecuteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var payment = await payments.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"Payment '{id}' was not found.");
        return payment.ToResponse(replayed: false);
    }
}

/// <summary>Lists recent payments (newest first).</summary>
public sealed class ListPaymentsUseCase(IPaymentRepository payments)
{
    public async Task<IReadOnlyList<PaymentResponse>> ExecuteAsync(int limit, CancellationToken cancellationToken = default)
    {
        var rows = await payments.ListAsync(Math.Clamp(limit, 1, 200), cancellationToken);
        return rows.Select(payment => payment.ToResponse(replayed: false)).ToList();
    }
}