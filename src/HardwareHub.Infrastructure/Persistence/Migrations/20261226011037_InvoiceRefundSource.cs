using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HardwareHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceRefundSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RefundedFrom",
                schema: "sales",
                table: "SalesInvoices",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RefundedFrom",
                schema: "sales",
                table: "SalesInvoices");
        }
    }
}
