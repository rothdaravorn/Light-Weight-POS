using LightWeightPOS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LightWeightPOS.Infrastructure.Data.Configurations;

public sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> builder)
    {
        builder.ToTable("Sales");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.ReceiptNumber).HasMaxLength(32).IsRequired();
        builder.Property(s => s.CheckoutToken).IsRequired();
        builder.Property(s => s.CashierId).HasMaxLength(450).IsRequired();
        builder.Property(s => s.Status).HasConversion<int>().IsRequired();
        builder.Property(s => s.CreatedAtUtc).IsRequired();

        builder.Property(s => s.SubtotalKhr).HasPrecision(18, 2);
        builder.Property(s => s.SubtotalUsd).HasPrecision(18, 2);
        builder.Property(s => s.DiscountPercent).HasPrecision(5, 2);
        builder.Property(s => s.DiscountTotalKhr).HasPrecision(18, 2);
        builder.Property(s => s.DiscountTotalUsd).HasPrecision(18, 2);
        builder.Property(s => s.TaxRatePercent).HasPrecision(5, 2);
        builder.Property(s => s.TaxTotalKhr).HasPrecision(18, 2);
        builder.Property(s => s.TaxTotalUsd).HasPrecision(18, 2);
        builder.Property(s => s.TotalKhr).HasPrecision(18, 2);
        builder.Property(s => s.TotalUsd).HasPrecision(18, 2);
        builder.Property(s => s.ExchangeRateKhrPerUsd).HasPrecision(18, 4);

        builder.HasIndex(s => s.ReceiptNumber).IsUnique();
        builder.HasIndex(s => s.CheckoutToken).IsUnique();
        builder.HasIndex(s => s.CreatedAtUtc);
        builder.HasIndex(s => s.CashierId);
        builder.HasIndex(s => new { s.Status, s.CreatedAtUtc });
        builder.HasIndex(s => new { s.BranchId, s.CreatedAtUtc });

        builder.HasOne(s => s.Cashier)
            .WithMany()
            .HasForeignKey(s => s.CashierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(s => s.Branch)
            .WithMany()
            .HasForeignKey(s => s.BranchId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class SaleItemConfiguration : IEntityTypeConfiguration<SaleItem>
{
    public void Configure(EntityTypeBuilder<SaleItem> builder)
    {
        builder.ToTable("SaleItems");
        builder.HasKey(i => i.Id);

        builder.Property(i => i.ProductName).HasMaxLength(120).IsRequired();
        builder.Property(i => i.Sku).HasMaxLength(32).IsRequired();
        builder.Property(i => i.Barcode).HasMaxLength(32).IsRequired();
        builder.Property(i => i.UnitPriceKhr).HasPrecision(18, 2);
        builder.Property(i => i.LineTotalKhr).HasPrecision(18, 2);
        builder.Property(i => i.Quantity).IsRequired();

        builder.HasIndex(i => i.SaleId);
        builder.HasIndex(i => i.ProductId);

        builder.HasOne(i => i.Sale)
            .WithMany(s => s.Items)
            .HasForeignKey(i => i.SaleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(i => i.Product)
            .WithMany()
            .HasForeignKey(i => i.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Method).HasConversion<int>().IsRequired();
        builder.Property(p => p.Status).HasConversion<int>().IsRequired();
        builder.Property(p => p.Currency).HasConversion<int>().IsRequired();
        builder.Property(p => p.Provider).HasMaxLength(64).IsRequired();
        builder.Property(p => p.ExternalReference).HasMaxLength(128);
        builder.Property(p => p.QrPayload).HasMaxLength(512);

        builder.Property(p => p.AmountKhr).HasPrecision(18, 2);
        builder.Property(p => p.AmountUsd).HasPrecision(18, 2);
        builder.Property(p => p.AmountTendered).HasPrecision(18, 2);
        builder.Property(p => p.ChangeAmount).HasPrecision(18, 2);
        builder.Property(p => p.ChangeAmountKhr).HasPrecision(18, 2);
        builder.Property(p => p.ChangeAmountUsd).HasPrecision(18, 2);
        builder.Property(p => p.ExchangeRateKhrPerUsd).HasPrecision(18, 4);

        builder.HasIndex(p => p.SaleId).IsUnique();
        builder.HasIndex(p => p.Method);
        builder.HasIndex(p => p.PaidAtUtc);

        builder.HasOne(p => p.Sale)
            .WithOne(s => s.Payment)
            .HasForeignKey<Payment>(p => p.SaleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
