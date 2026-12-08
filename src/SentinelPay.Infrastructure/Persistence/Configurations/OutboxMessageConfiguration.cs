using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SentinelPay.Domain.Entities;

namespace SentinelPay.Infrastructure.Persistence.Configurations;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.AggregateId).IsRequired();
        builder.HasIndex(message => message.AggregateId);
        builder.Property(message => message.WebhookEndpointId).IsRequired();
        builder
            .HasOne(message => message.WebhookEndpoint)
            .WithMany()
            .HasForeignKey(message => message.WebhookEndpointId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(message => message.EventType).HasMaxLength(64).IsRequired();
        builder.Property(message => message.Payload).IsRequired();
        builder.Property(message => message.Status).IsRequired();
        builder.Property(message => message.AttemptCount).IsRequired();
        builder.Property(message => message.LastError).HasMaxLength(512);
        builder.Property(message => message.OriginTraceId).HasMaxLength(32);
        builder.Property(message => message.OriginSpanId).HasMaxLength(32);
        builder.HasIndex(message => new { message.Status, message.CreatedAtUtc });
        builder.Property(message => message.CreatedAtUtc).IsRequired();
    }
}