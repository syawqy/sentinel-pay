using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using SentinelPay.Api.Common;
using SentinelPay.Application;
using SentinelPay.Infrastructure;
using SentinelPay.Infrastructure.Outbox;
using SentinelPay.Infrastructure.Persistence;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddOpenApi();
builder.Services.AddSingleton<SandboxDeliveryLog>();

// ── OpenTelemetry ─────────────────────────────────────────────────────────────
// Automatic instrumentation for ASP.NET Core (server requests), EF Core (SQL), HttpClient
// (webhook deliveries) and StackExchange.Redis (idempotency store), plus the custom
// "SentinelPay.Outbox" source so the outbox worker joins the same distributed trace.
// Exporter: OTLP when OTEL_EXPORTER_OTLP_ENDPOINT is set (compose → Jaeger), otherwise the
// console exporter (disabled in tests via OpenTelemetry:Console=false).
var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
var consoleExporterEnabled = !string.Equals(builder.Configuration["OpenTelemetry:Console"], "false", StringComparison.OrdinalIgnoreCase);

builder.Services.AddOpenTelemetry().WithTracing(tracing =>
{
    tracing
        .AddAspNetCoreInstrumentation()
        .AddEntityFrameworkCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRedisInstrumentation()
        .AddSource(OutboxWorker.ActivitySourceName);

    if (!string.IsNullOrWhiteSpace(otlpEndpoint))
    {
        tracing.AddOtlpExporter(exporter => exporter.Endpoint = new Uri(otlpEndpoint));
    }
    else if (consoleExporterEnabled)
    {
        tracing.AddConsoleExporter();
    }
});

var app = builder.Build();

// Apply EF migrations so one `docker compose up` (or `make run`) is self-contained.
for (var attempt = 1; ; attempt++)
{
    try
    {
        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        await database.Database.MigrateAsync();
        break;
    }
    catch (Exception) when (attempt < 3)
    {
        await Task.Delay(500);
    }
}

app.UseExceptionHandler();
app.UseIdempotency();

app.UseDefaultFiles();   // "/" -> /index.html: the built-in dashboard
app.UseStaticFiles();    // wwwroot: index.html, app.js, styles.css

app.MapControllers();
app.MapOpenApi();                // /openapi/v1.json
app.MapScalarApiReference();     // /scalar/v1

app.MapGet("/api/info", () => Results.Json(new
{
    service = "SentinelPay",
    description = "Idempotent payment & webhook gateway (.NET 10, PostgreSQL, Redis).",
    docs = "/scalar/v1",
    openapi = "/openapi/v1.json",
    health = "/health",
}));

app.MapGet("/health", () => Results.Json(new
{
    status = "Healthy",
    service = "SentinelPay",
    utcNow = DateTime.UtcNow,
}));

await app.RunAsync();

/// <summary>Entry point marker so Microsoft.AspNetCore.Mvc.Testing can host the app.</summary>
public partial class Program;