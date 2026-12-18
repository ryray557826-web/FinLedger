using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinLedger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSalesCrmPipeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SALES_DEALS",
                columns: table => new
                {
                    DealID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DealNumber = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    CustomerID = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Stage = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ExpectedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    WinProbability = table.Column<int>(type: "int", nullable: false),
                    EstimatedCloseDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ConvertedInvoiceID = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SALES_DEALS", x => x.DealID);
                    table.ForeignKey(
                        name: "FK_SALES_DEALS_CUSTOMERS_CustomerID",
                        column: x => x.CustomerID,
                        principalTable: "CUSTOMERS",
                        principalColumn: "CustomerID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SALES_DEALS_INVOICES_ConvertedInvoiceID",
                        column: x => x.ConvertedInvoiceID,
                        principalTable: "INVOICES",
                        principalColumn: "InvoiceID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SALES_DEALS_ConvertedInvoiceID",
                table: "SALES_DEALS",
                column: "ConvertedInvoiceID");

            migrationBuilder.CreateIndex(
                name: "IX_SALES_DEALS_CustomerID",
                table: "SALES_DEALS",
                column: "CustomerID");

            migrationBuilder.CreateIndex(
                name: "IX_SALES_DEALS_DealNumber",
                table: "SALES_DEALS",
                column: "DealNumber",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SALES_DEALS");
        }
    }
}
