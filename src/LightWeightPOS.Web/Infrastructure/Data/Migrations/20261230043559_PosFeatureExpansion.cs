using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LightWeightPOS.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261230043559_PosFeatureExpansion : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "LockoutMinutes",
            table: "StoreSettings",
            type: "int",
            nullable: false,
            defaultValue: 5);

        migrationBuilder.AddColumn<int>(
            name: "MaxFailedLoginAttempts",
            table: "StoreSettings",
            type: "int",
            nullable: false,
            defaultValue: 5);

        migrationBuilder.AddColumn<int>(
            name: "PasswordMinLength",
            table: "StoreSettings",
            type: "int",
            nullable: false,
            defaultValue: 10);

        migrationBuilder.AddColumn<bool>(
            name: "PasswordRequireDigit",
            table: "StoreSettings",
            type: "bit",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "PasswordRequireLowercase",
            table: "StoreSettings",
            type: "bit",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "PasswordRequireNonAlphanumeric",
            table: "StoreSettings",
            type: "bit",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "PasswordRequireUppercase",
            table: "StoreSettings",
            type: "bit",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<string>(
            name: "ReceiptNumberFormat",
            table: "StoreSettings",
            type: "nvarchar(64)",
            maxLength: 64,
            nullable: false,
            defaultValue: "{PREFIX}-{DATE}-{SEQ:000000}");

        migrationBuilder.AddColumn<string>(
            name: "ImagePath",
            table: "Products",
            type: "nvarchar(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "AuditLogs",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                Category = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Action = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                ActorUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                ActorName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                ActorEmail = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                ActorRole = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                IpAddress = table.Column<string>(type: "nvarchar(45)", maxLength: 45, nullable: true),
                TargetType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                TargetId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                TargetName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                Details = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                OldValuesJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                NewValuesJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                Outcome = table.Column<string>(type: "nvarchar(max)", nullable: false),
                FailureReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditLogs", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Branches",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Description = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                Address = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Branches", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditLogs_ActorRole",
            table: "AuditLogs",
            column: "ActorRole");

        migrationBuilder.CreateIndex(
            name: "IX_AuditLogs_ActorUserId",
            table: "AuditLogs",
            column: "ActorUserId");

        migrationBuilder.CreateIndex(
            name: "IX_AuditLogs_Category",
            table: "AuditLogs",
            column: "Category");

        migrationBuilder.CreateIndex(
            name: "IX_AuditLogs_OccurredAtUtc",
            table: "AuditLogs",
            column: "OccurredAtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_Branches_IsActive",
            table: "Branches",
            column: "IsActive");

        migrationBuilder.CreateIndex(
            name: "IX_Branches_Name",
            table: "Branches",
            column: "Name",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AuditLogs");

        migrationBuilder.DropTable(
            name: "Branches");

        migrationBuilder.DropColumn(
            name: "LockoutMinutes",
            table: "StoreSettings");

        migrationBuilder.DropColumn(
            name: "MaxFailedLoginAttempts",
            table: "StoreSettings");

        migrationBuilder.DropColumn(
            name: "PasswordMinLength",
            table: "StoreSettings");

        migrationBuilder.DropColumn(
            name: "PasswordRequireDigit",
            table: "StoreSettings");

        migrationBuilder.DropColumn(
            name: "PasswordRequireLowercase",
            table: "StoreSettings");

        migrationBuilder.DropColumn(
            name: "PasswordRequireNonAlphanumeric",
            table: "StoreSettings");

        migrationBuilder.DropColumn(
            name: "PasswordRequireUppercase",
            table: "StoreSettings");

        migrationBuilder.DropColumn(
            name: "ReceiptNumberFormat",
            table: "StoreSettings");

        migrationBuilder.DropColumn(
            name: "ImagePath",
            table: "Products");
    }
}
