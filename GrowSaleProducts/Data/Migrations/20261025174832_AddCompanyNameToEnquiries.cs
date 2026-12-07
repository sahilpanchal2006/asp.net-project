using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GrowSaleProducts.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyNameToEnquiries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CompanyName",
                table: "Enquiries",
                type: "TEXT",
                maxLength: 150,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CompanyName",
                table: "Enquiries");
        }
    }
}
