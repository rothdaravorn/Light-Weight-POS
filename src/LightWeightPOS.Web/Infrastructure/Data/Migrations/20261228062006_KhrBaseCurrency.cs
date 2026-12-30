using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LightWeightPOS.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class _20261228062006_KhrBaseCurrency : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "UnitPriceUsd",
            table: "SaleItems",
            newName: "UnitPriceKhr");

        migrationBuilder.RenameColumn(
            name: "LineTotalUsd",
            table: "SaleItems",
            newName: "LineTotalKhr");

        migrationBuilder.AddColumn<decimal>(
            name: "DiscountTotalKhr",
            table: "Sales",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "SubtotalKhr",
            table: "Sales",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "TaxTotalKhr",
            table: "Sales",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitPrice",
            table: "Products",
            type: "decimal(18,0)",
            precision: 18,
            scale: 0,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,2)",
            oldPrecision: 18,
            oldScale: 2);

        migrationBuilder.AlterColumn<decimal>(
            name: "CostPrice",
            table: "Products",
            type: "decimal(18,0)",
            precision: 18,
            scale: 0,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,2)",
            oldPrecision: 18,
            oldScale: 2);

        migrationBuilder.AddColumn<decimal>(
            name: "AmountKhr",
            table: "Payments",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "ChangeAmountKhr",
            table: "Payments",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DiscountTotalKhr",
            table: "Sales");

        migrationBuilder.DropColumn(
            name: "SubtotalKhr",
            table: "Sales");

        migrationBuilder.DropColumn(
            name: "TaxTotalKhr",
            table: "Sales");

        migrationBuilder.DropColumn(
            name: "AmountKhr",
            table: "Payments");

        migrationBuilder.DropColumn(
            name: "ChangeAmountKhr",
            table: "Payments");

        migrationBuilder.RenameColumn(
            name: "UnitPriceKhr",
            table: "SaleItems",
            newName: "UnitPriceUsd");

        migrationBuilder.RenameColumn(
            name: "LineTotalKhr",
            table: "SaleItems",
            newName: "LineTotalUsd");

        migrationBuilder.AlterColumn<decimal>(
            name: "UnitPrice",
            table: "Products",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,0)",
            oldPrecision: 18,
            oldScale: 0);

        migrationBuilder.AlterColumn<decimal>(
            name: "CostPrice",
            table: "Products",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "decimal(18,0)",
            oldPrecision: 18,
            oldScale: 0);
    }
}
