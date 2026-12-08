using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SentinelPay.Domain.Entities;

namespace SentinelPay.Infrastructure.Persistence.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments");
        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.Amount).HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(payment => payment.Currency).HasMaxLength(3).IsRequired();
        builder.Property(payment => payment.Description).HasMaxLength(200);
        builder.Property(payment => payment.Status).IsRequired();
        builder.Property(payment => payment.IdempotencyKey).HasMaxLength(128).IsRequired();
        builder.Property(payment => payment.RequestHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(payment => payment.IdempotencyKey).IsUnique();
        builder.Property(payment => payment.CreatedAtUtc).IsRequired();
        builder.Ignore(payment => payment.Money);
    }
}