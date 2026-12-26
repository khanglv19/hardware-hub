using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HardwareHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PriceRoundingFrom100k : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Cài đặt đã lưu với mức mặc định cũ (10.000đ) cũng chuyển sang 100.000đ
            migrationBuilder.Sql("""UPDATE [system].[Settings] SET [Value] = REPLACE([Value], N'"PriceRoundingThreshold":10000,', N'"PriceRoundingThreshold":100000,');""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
