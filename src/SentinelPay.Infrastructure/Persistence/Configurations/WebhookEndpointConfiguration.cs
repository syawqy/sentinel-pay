using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SentinelPay.Domain.Entities;

namespace SentinelPay.Infrastructure.Persistence.Configurations;

public sealed class WebhookEndpointConfiguration : IEntityTypeConfiguration<WebhookEndpoint>
{
    public void Configure(EntityTypeBuilder<WebhookEndpoint> builder)
    {
        builder.ToTable("webhook_endpoints");
        builder.HasKey(endpoint => endpoint.Id);
        builder.Property(endpoint => endpoint.Url).HasMaxLength(2048).IsRequired();
        builder.Property(endpoint => endpoint.Secret).HasMaxLength(256).IsRequired();
        builder.Property(endpoint => endpoint.IsActive).IsRequired();
        builder.Property(endpoint => endpoint.CreatedAtUtc).IsRequired();
    }
}