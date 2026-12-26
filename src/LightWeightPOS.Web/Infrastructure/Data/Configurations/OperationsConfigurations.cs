using LightWeightPOS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LightWeightPOS.Infrastructure.Data.Configurations;

public sealed class StockAdjustmentConfiguration : IEntityTypeConfiguration<StockAdjustment>
{
    public void Configure(EntityTypeBuilder<StockAdjustment> builder)
    {
        builder.ToTable("StockAdjustments");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.QuantityChange).IsRequired();
        builder.Property(a => a.StockBefore).IsRequired();
        builder.Property(a => a.StockAfter).IsRequired();
        builder.Property(a => a.Reason).HasMaxLength(80).IsRequired();
        builder.Property(a => a.Note).HasMaxLength(200);
        builder.Property(a => a.AdjustedByUserId).HasMaxLength(450).IsRequired();
        builder.Property(a => a.CreatedAtUtc).IsRequired();

        builder.HasIndex(a => a.ProductId);
        builder.HasIndex(a => a.CreatedAtUtc);
        builder.HasIndex(a => a.AdjustedByUserId);

        builder.HasOne(a => a.Product)
            .WithMany(p => p.StockAdjustments)
            .HasForeignKey(a => a.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.AdjustedByUser)
            .WithMany()
            .HasForeignKey(a => a.AdjustedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StoreSettingsConfiguration : IEntityTypeConfiguration<StoreSettings>
{
    public void Configure(EntityTypeBuilder<StoreSettings> builder)
    {
        builder.ToTable("StoreSettings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.StoreName).HasMaxLength(100).IsRequired();
        builder.Property(s => s.Address).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Phone).HasMaxLength(30).IsRequired();
        builder.Property(s => s.ReceiptFooter).HasMaxLength(160).IsRequired();
        builder.Property(s => s.ReceiptPrefix).HasMaxLength(4).IsRequired();

        builder.Property(s => s.TaxRatePercent).HasPrecision(5, 2);
        builder.Property(s => s.ExchangeRateKhrPerUsd).HasPrecision(18, 4);
        builder.Property(s => s.MaxManualDiscountPercent).HasPrecision(5, 2);

        builder.Property(s => s.KhqrBakongAccountId).HasMaxLength(64).IsRequired();
        builder.Property(s => s.KhqrMerchantName).HasMaxLength(25).IsRequired();
        builder.Property(s => s.KhqrMerchantCity).HasMaxLength(15).IsRequired();
        builder.Property(s => s.KhqrMobileNumber).HasMaxLength(25).IsRequired();
        builder.Property(s => s.KhqrStoreLabel).HasMaxLength(25).IsRequired();
        builder.Property(s => s.KhqrTerminalLabel).HasMaxLength(25).IsRequired();
        builder.Property(s => s.KhqrMerchantCategoryCode).HasMaxLength(4).IsRequired();
    }
}

public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(u => u.FullName).HasMaxLength(100).IsRequired();
        builder.Property(u => u.IsActive).HasDefaultValue(true);
        builder.Property(u => u.CreatedAtUtc).IsRequired();
    }
}
