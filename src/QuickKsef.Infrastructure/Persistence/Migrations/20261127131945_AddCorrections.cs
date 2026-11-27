using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuickKsef.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CorrectedInvoiceId",
                table: "Invoices",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "CorrectedIssueDate",
                table: "Invoices",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CorrectedKsefNumber",
                table: "Invoices",
                type: "char(35)",
                unicode: false,
                fixedLength: true,
                maxLength: 35,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CorrectedNumber",
                table: "Invoices",
                type: "varchar(30)",
                unicode: false,
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CorrectionReason",
                table: "Invoices",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "Invoices",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "Regular"); // every invoice so far is a regular one

            migrationBuilder.CreateTable(
                name: "InvoiceLinesBefore",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,6)", nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    UnitNetPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    VatRate = table.Column<string>(type: "varchar(2)", unicode: false, maxLength: 2, nullable: false),
                    NetAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvoiceLinesBefore", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InvoiceLinesBefore_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_CorrectedInvoiceId",
                table: "Invoices",
                column: "CorrectedInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceLinesBefore_InvoiceId",
                table: "InvoiceLinesBefore",
                column: "InvoiceId");

            migrationBuilder.AddForeignKey(
                name: "FK_Invoices_Invoices_CorrectedInvoiceId",
                table: "Invoices",
                column: "CorrectedInvoiceId",
                principalTable: "Invoices",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Invoices_Invoices_CorrectedInvoiceId",
                table: "Invoices");

            migrationBuilder.DropTable(
                name: "InvoiceLinesBefore");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_CorrectedInvoiceId",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CorrectedInvoiceId",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CorrectedIssueDate",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CorrectedKsefNumber",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CorrectedNumber",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CorrectionReason",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Invoices");
        }
    }
}
