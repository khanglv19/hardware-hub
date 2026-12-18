using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HardwareHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CategoryCodePrefix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CodePrefix",
                schema: "catalog",
                table: "Categories",
                type: "varchar(2)",
                unicode: false,
                maxLength: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Categories_CodePrefix",
                schema: "catalog",
                table: "Categories",
                column: "CodePrefix",
                unique: true,
                filter: "[CodePrefix] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Categories_CodePrefix",
                schema: "catalog",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "CodePrefix",
                schema: "catalog",
                table: "Categories");
        }
    }
}
