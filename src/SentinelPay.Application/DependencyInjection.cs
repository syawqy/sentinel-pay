using Microsoft.Extensions.DependencyInjection;
using SentinelPay.Application.Outbox;
using SentinelPay.Application.Payments;
using SentinelPay.Application.Webhooks;

namespace SentinelPay.Application;

/// <summary>Composition root for the application layer (use cases).</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<CreatePaymentUseCase>();
        services.AddScoped<GetPaymentUseCase>();
        services.AddScoped<ListPaymentsUseCase>();
        services.AddScoped<RegisterWebhookUseCase>();
        services.AddScoped<ListWebhooksUseCase>();
        services.AddScoped<GetOutboxMessagesUseCase>();
        return services;
    }
}