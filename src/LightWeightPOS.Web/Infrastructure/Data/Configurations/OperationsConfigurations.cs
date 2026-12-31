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
        builder.Property(s => s.ReceiptNumberFormat).HasMaxLength(64).IsRequired();
        builder.Property(s => s.LogoPath).HasMaxLength(255);

        builder.Property(s => s.PasswordMinLength).HasDefaultValue(10);
        builder.Property(s => s.PasswordRequireUppercase).HasDefaultValue(true);
        builder.Property(s => s.PasswordRequireLowercase).HasDefaultValue(true);
        builder.Property(s => s.PasswordRequireDigit).HasDefaultValue(true);
        builder.Property(s => s.PasswordRequireNonAlphanumeric).HasDefaultValue(true);
        builder.Property(s => s.MaxFailedLoginAttempts).HasDefaultValue(5);
        builder.Property(s => s.LockoutMinutes).HasDefaultValue(5);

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

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("AuditLogs");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.OccurredAtUtc).IsRequired();
        builder.Property(a => a.Category).IsRequired().HasMaxLength(50);
        builder.Property(a => a.Action).IsRequired().HasMaxLength(100);
        builder.Property(a => a.ActorUserId).HasMaxLength(450);
        builder.Property(a => a.ActorName).HasMaxLength(100);
        builder.Property(a => a.ActorEmail).HasMaxLength(255);
        builder.Property(a => a.ActorRole).HasMaxLength(50);
        builder.Property(a => a.IpAddress).HasMaxLength(45);
        builder.Property(a => a.TargetType).HasMaxLength(50);
        builder.Property(a => a.TargetId).HasMaxLength(50);
        builder.Property(a => a.TargetName).HasMaxLength(255);
        builder.Property(a => a.Details).HasMaxLength(1000);
        builder.Property(a => a.OldValuesJson).HasMaxLength(4000);
        builder.Property(a => a.NewValuesJson).HasMaxLength(4000);
        builder.Property(a => a.Outcome).IsRequired();
        builder.Property(a => a.FailureReason).HasMaxLength(1000);

        // Indexes for efficient querying
        builder.HasIndex(a => a.OccurredAtUtc);
        builder.HasIndex(a => a.Category);
        builder.HasIndex(a => a.ActorUserId);
        builder.HasIndex(a => a.ActorRole);
    }
}

public sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.ToTable("Branches");
        builder.HasKey(b => b.Id);

        builder.Property(b => b.Name).IsRequired().HasMaxLength(100);
        builder.Property(b => b.Description).HasMaxLength(255);
        builder.Property(b => b.Address).HasMaxLength(255);
        builder.Property(b => b.IsActive).IsRequired().HasDefaultValue(true);
        builder.Property(b => b.CreatedAtUtc).IsRequired();

        builder.HasIndex(b => b.Name).IsUnique();
        builder.HasIndex(b => b.IsActive);
    }
}