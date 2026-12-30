using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HardwareHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IndexesForReading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StockMovements_SourceDocumentId",
                schema: "inventory",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_StockCountLines_StockCountId",
                schema: "inventory",
                table: "StockCountLines");

            migrationBuilder.DropIndex(
                name: "IX_SalesPayments_SalesInvoiceId",
                schema: "sales",
                table: "SalesPayments");

            migrationBuilder.DropIndex(
                name: "IX_SalesInvoices_Status_CompletedAt",
                schema: "sales",
                table: "SalesInvoices");

            migrationBuilder.DropIndex(
                name: "IX_SalesInvoiceLines_SalesInvoiceId",
                schema: "sales",
                table: "SalesInvoiceLines");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseReceiptLines_PurchaseReceiptId",
                schema: "purchasing",
                table: "PurchaseReceiptLines");

            migrationBuilder.DropIndex(
                name: "IX_ProductUnits_ProductId",
                schema: "catalog",
                table: "ProductUnits");

            migrationBuilder.DropIndex(
                name: "IX_PriceEntries_ProductUnitId_Tier_CustomerId_EffectiveFrom",
                schema: "pricing",
                table: "PriceEntries");

            migrationBuilder.DropIndex(
                name: "IX_DebtItems_PartyType_PartyId_IsVoided",
                schema: "debts",
                table: "DebtItems");

            migrationBuilder.DropIndex(
                name: "IX_CounterOrders_CashierId_Status",
                schema: "sales",
                table: "CounterOrders");

            migrationBuilder.DropIndex(
                name: "IX_CashTransactions_ShiftId",
                schema: "cash",
                table: "CashTransactions");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_SourceDocumentId",
                schema: "inventory",
                table: "StockMovements",
                column: "SourceDocumentId")
                .Annotation("SqlServer:Include", new[] { "Type", "ProductId", "Quantity", "UnitCost" });

            migrationBuilder.CreateIndex(
                name: "IX_StockCountLines_StockCountId",
                schema: "inventory",
                table: "StockCountLines",
                column: "StockCountId")
                .Annotation("SqlServer:Include", new[] { "Counted", "SnapshotQuantity" });

            migrationBuilder.CreateIndex(
                name: "IX_SalesPayments_SalesInvoiceId",
                schema: "sales",
                table: "SalesPayments",
                column: "SalesInvoiceId")
                .Annotation("SqlServer:Include", new[] { "Method", "Amount" });

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoices_CompletedAt",
                schema: "sales",
                table: "SalesInvoices",
                column: "CompletedAt")
                .Annotation("SqlServer:Include", new[] { "Status", "Number", "CustomerId", "CashierId", "OrderDiscount", "RoundingDiscount" });

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoiceLines_SalesInvoiceId",
                schema: "sales",
                table: "SalesInvoiceLines",
                column: "SalesInvoiceId")
                .Annotation("SqlServer:Include", new[] { "ProductId", "Quantity", "ConversionFactor", "UnitPrice", "Discount" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseReceiptLines_PurchaseReceiptId",
                schema: "purchasing",
                table: "PurchaseReceiptLines",
                column: "PurchaseReceiptId")
                .Annotation("SqlServer:Include", new[] { "Quantity", "UnitCost" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductUnits_ProductId",
                schema: "catalog",
                table: "ProductUnits",
                column: "ProductId")
                .Annotation("SqlServer:Include", new[] { "Name", "Factor", "IsBase" });

            migrationBuilder.CreateIndex(
                name: "IX_PriceEntries_ProductUnitId_Tier_CustomerId_EffectiveFrom",
                schema: "pricing",
                table: "PriceEntries",
                columns: new[] { "ProductUnitId", "Tier", "CustomerId", "EffectiveFrom" })
                .Annotation("SqlServer:Include", new[] { "Price", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_DebtItems_PartyType_PartyId_IsVoided",
                schema: "debts",
                table: "DebtItems",
                columns: new[] { "PartyType", "PartyId", "IsVoided" })
                .Annotation("SqlServer:Include", new[] { "OriginalAmount", "SettledAmount", "IncurredAt", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_CounterOrders_CashierId_Status_CreatedAt",
                schema: "sales",
                table: "CounterOrders",
                columns: new[] { "CashierId", "Status", "CreatedAt" },
                filter: "[Status] IN (1, 2)");

            migrationBuilder.CreateIndex(
                name: "IX_CashTransactions_OccurredAt",
                schema: "cash",
                table: "CashTransactions",
                column: "OccurredAt",
                filter: "[Category] = 5")
                .Annotation("SqlServer:Include", new[] { "Direction", "Amount" });

            migrationBuilder.CreateIndex(
                name: "IX_CashTransactions_ShiftId",
                schema: "cash",
                table: "CashTransactions",
                column: "ShiftId")
                .Annotation("SqlServer:Include", new[] { "Method", "Direction", "Amount" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StockMovements_SourceDocumentId",
                schema: "inventory",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_StockCountLines_StockCountId",
                schema: "inventory",
                table: "StockCountLines");

            migrationBuilder.DropIndex(
                name: "IX_SalesPayments_SalesInvoiceId",
                schema: "sales",
                table: "SalesPayments");

            migrationBuilder.DropIndex(
                name: "IX_SalesInvoices_CompletedAt",
                schema: "sales",
                table: "SalesInvoices");

            migrationBuilder.DropIndex(
                name: "IX_SalesInvoiceLines_SalesInvoiceId",
                schema: "sales",
                table: "SalesInvoiceLines");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseReceiptLines_PurchaseReceiptId",
                schema: "purchasing",
                table: "PurchaseReceiptLines");

            migrationBuilder.DropIndex(
                name: "IX_ProductUnits_ProductId",
                schema: "catalog",
                table: "ProductUnits");

            migrationBuilder.DropIndex(
                name: "IX_PriceEntries_ProductUnitId_Tier_CustomerId_EffectiveFrom",
                schema: "pricing",
                table: "PriceEntries");

            migrationBuilder.DropIndex(
                name: "IX_DebtItems_PartyType_PartyId_IsVoided",
                schema: "debts",
                table: "DebtItems");

            migrationBuilder.DropIndex(
                name: "IX_CounterOrders_CashierId_Status_CreatedAt",
                schema: "sales",
                table: "CounterOrders");

            migrationBuilder.DropIndex(
                name: "IX_CashTransactions_OccurredAt",
                schema: "cash",
                table: "CashTransactions");

            migrationBuilder.DropIndex(
                name: "IX_CashTransactions_ShiftId",
                schema: "cash",
                table: "CashTransactions");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_SourceDocumentId",
                schema: "inventory",
                table: "StockMovements",
                column: "SourceDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_StockCountLines_StockCountId",
                schema: "inventory",
                table: "StockCountLines",
                column: "StockCountId");

            migrationBuilder.CreateIndex(
                name: "IX_SalesPayments_SalesInvoiceId",
                schema: "sales",
                table: "SalesPayments",
                column: "SalesInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoices_Status_CompletedAt",
                schema: "sales",
                table: "SalesInvoices",
                columns: new[] { "Status", "CompletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoiceLines_SalesInvoiceId",
                schema: "sales",
                table: "SalesInvoiceLines",
                column: "SalesInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseReceiptLines_PurchaseReceiptId",
                schema: "purchasing",
                table: "PurchaseReceiptLines",
                column: "PurchaseReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductUnits_ProductId",
                schema: "catalog",
                table: "ProductUnits",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_PriceEntries_ProductUnitId_Tier_CustomerId_EffectiveFrom",
                schema: "pricing",
                table: "PriceEntries",
                columns: new[] { "ProductUnitId", "Tier", "CustomerId", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_DebtItems_PartyType_PartyId_IsVoided",
                schema: "debts",
                table: "DebtItems",
                columns: new[] { "PartyType", "PartyId", "IsVoided" });

            migrationBuilder.CreateIndex(
                name: "IX_CounterOrders_CashierId_Status",
                schema: "sales",
                table: "CounterOrders",
                columns: new[] { "CashierId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CashTransactions_ShiftId",
                schema: "cash",
                table: "CashTransactions",
                column: "ShiftId");
        }
    }
}
