using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LightWeightPOS.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261231021824_AddBranchScopingAndStoreLogo : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "LogoPath",
            table: "StoreSettings",
            type: "nvarchar(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "BranchId",
            table: "Sales",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "BranchId",
            table: "Products",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Sales_BranchId_CreatedAtUtc",
            table: "Sales",
            columns: new[] { "BranchId", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_Products_BranchId",
            table: "Products",
            column: "BranchId");

        migrationBuilder.AddForeignKey(
            name: "FK_Products_Branches_BranchId",
            table: "Products",
            column: "BranchId",
            principalTable: "Branches",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_Sales_Branches_BranchId",
            table: "Sales",
            column: "BranchId",
            principalTable: "Branches",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Products_Branches_BranchId",
            table: "Products");

        migrationBuilder.DropForeignKey(
            name: "FK_Sales_Branches_BranchId",
            table: "Sales");

        migrationBuilder.DropIndex(
            name: "IX_Sales_BranchId_CreatedAtUtc",
            table: "Sales");

        migrationBuilder.DropIndex(
            name: "IX_Products_BranchId",
            table: "Products");

        migrationBuilder.DropColumn(
            name: "LogoPath",
            table: "StoreSettings");

        migrationBuilder.DropColumn(
            name: "BranchId",
            table: "Sales");

        migrationBuilder.DropColumn(
            name: "BranchId",
            table: "Products");
    }
}
