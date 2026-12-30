using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HardwareHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveUnusedColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Categories_Categories_ParentId",
                schema: "catalog",
                table: "Categories");

            migrationBuilder.DropIndex(
                name: "IX_Categories_ParentId",
                schema: "catalog",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "MaxDiscountPercent",
                schema: "identity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ConfirmedBy",
                schema: "cash",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "VarianceNote",
                schema: "cash",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "Note",
                schema: "purchasing",
                table: "PurchaseReceipts");

            migrationBuilder.DropColumn(
                name: "IsClosed",
                schema: "partners",
                table: "CustomerProjects");

            migrationBuilder.DropColumn(
                name: "ParentId",
                schema: "catalog",
                table: "Categories");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "MaxDiscountPercent",
                schema: "identity",
                table: "Users",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "ConfirmedBy",
                schema: "cash",
                table: "Shifts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VarianceNote",
                schema: "cash",
                table: "Shifts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                schema: "purchasing",
                table: "PurchaseReceipts",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsClosed",
                schema: "partners",
                table: "CustomerProjects",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "ParentId",
                schema: "catalog",
                table: "Categories",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Categories_ParentId",
                schema: "catalog",
                table: "Categories",
                column: "ParentId");

            migrationBuilder.AddForeignKey(
                name: "FK_Categories_Categories_ParentId",
                schema: "catalog",
                table: "Categories",
                column: "ParentId",
                principalSchema: "catalog",
                principalTable: "Categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
