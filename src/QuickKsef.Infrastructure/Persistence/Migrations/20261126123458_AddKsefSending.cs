using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuickKsef.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKsefSending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "KsefAcceptedAt",
                table: "Invoices",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KsefError",
                table: "Invoices",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KsefInvoiceReference",
                table: "Invoices",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KsefNumber",
                table: "Invoices",
                type: "char(35)",
                unicode: false,
                fixedLength: true,
                maxLength: 35,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KsefSessionReference",
                table: "Invoices",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KsefStatus",
                table: "Invoices",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "KsefConnectedAt",
                table: "Companies",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtectedKsefToken",
                table: "Companies",
                type: "varchar(2000)",
                unicode: false,
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DataProtectionKeys",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FriendlyName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Xml = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DataProtectionKeys", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "KsefUpos",
                columns: table => new
                {
                    InvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KsefUpos", x => x.InvoiceId);
                    table.ForeignKey(
                        name: "FK_KsefUpos_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DataProtectionKeys");

            migrationBuilder.DropTable(
                name: "KsefUpos");

            migrationBuilder.DropColumn(
                name: "KsefAcceptedAt",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "KsefError",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "KsefInvoiceReference",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "KsefNumber",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "KsefSessionReference",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "KsefStatus",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "KsefConnectedAt",
                table: "Companies");

            migrationBuilder.DropColumn(
                name: "ProtectedKsefToken",
                table: "Companies");
        }
    }
}
