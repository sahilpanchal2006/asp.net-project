using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GrowSaleProducts.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOnlinePayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OnlinePaymentId",
                table: "Payments",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OnlinePayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    InvoiceId = table.Column<int>(type: "INTEGER", nullable: false),
                    GatewayOrderId = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    GatewayPaymentId = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    Amount = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PaidAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OnlinePayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OnlinePayments_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_OnlinePaymentId",
                table: "Payments",
                column: "OnlinePaymentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OnlinePayments_GatewayOrderId",
                table: "OnlinePayments",
                column: "GatewayOrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OnlinePayments_InvoiceId",
                table: "OnlinePayments",
                column: "InvoiceId");

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_OnlinePayments_OnlinePaymentId",
                table: "Payments",
                column: "OnlinePaymentId",
                principalTable: "OnlinePayments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Payments_OnlinePayments_OnlinePaymentId",
                table: "Payments");

            migrationBuilder.DropTable(
                name: "OnlinePayments");

            migrationBuilder.DropIndex(
                name: "IX_Payments_OnlinePaymentId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "OnlinePaymentId",
                table: "Payments");
        }
    }
}
