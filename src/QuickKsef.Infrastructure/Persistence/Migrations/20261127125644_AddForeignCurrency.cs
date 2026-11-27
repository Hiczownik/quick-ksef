using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuickKsef.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddForeignCurrency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                table: "Invoices",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExchangeRateCurrency",
                table: "Invoices",
                type: "char(3)",
                unicode: false,
                fixedLength: true,
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExchangeRateDate",
                table: "Invoices",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExchangeRateTable",
                table: "Invoices",
                type: "varchar(30)",
                unicode: false,
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossTotalPln",
                table: "Invoices",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "NetTotalPln",
                table: "Invoices",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VatTotalPln",
                table: "Invoices",
                type: "decimal(18,2)",
                nullable: true);

            // Every invoice so far is in PLN: its PLN totals are its totals. Without this the dashboard,
            // which now sums the PLN columns, would lose all earlier sales.
            migrationBuilder.Sql(
                "UPDATE Invoices SET NetTotalPln = NetTotal, VatTotalPln = VatTotal, GrossTotalPln = GrossTotal WHERE Currency = 'PLN';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ExchangeRateCurrency",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ExchangeRateDate",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ExchangeRateTable",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "GrossTotalPln",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "NetTotalPln",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "VatTotalPln",
                table: "Invoices");
        }
    }
}
