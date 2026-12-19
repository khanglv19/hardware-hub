using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HardwareHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ShiftCashCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CashCount",
                schema: "cash",
                table: "Shifts",
                type: "varchar(300)",
                unicode: false,
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CashCount",
                schema: "cash",
                table: "Shifts");
        }
    }
}
