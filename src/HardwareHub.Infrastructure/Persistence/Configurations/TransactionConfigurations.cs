using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using HardwareHub.Domain.Cash;
using HardwareHub.Domain.Catalog;
using HardwareHub.Domain.Debts;
using HardwareHub.Domain.Identity;
using HardwareHub.Domain.Inventory;
using HardwareHub.Domain.Partners;
using HardwareHub.Domain.Purchasing;
using HardwareHub.Domain.Sales;

namespace HardwareHub.Infrastructure.Persistence.Configurations;

internal sealed class SalesInvoiceConfiguration : IEntityTypeConfiguration<SalesInvoice>
{
    public void Configure(EntityTypeBuilder<SalesInvoice> b)
    {
        b.ToTable("SalesInvoices", "sales");
        b.Property(x => x.Number).HasMaxLength(30);
        b.HasIndex(x => x.Number).IsUnique().HasFilter("[Number] IS NOT NULL");
        b.HasIndex(x => new { x.CustomerId, x.CompletedAt });
        b.HasIndex(x => new { x.Status, x.CompletedAt });
        b.Property(x => x.Note).HasMaxLength(1000);
        b.Property(x => x.CancelReason).HasMaxLength(500);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CashierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);

        b.HasMany(x => x.Lines).WithOne().HasForeignKey("SalesInvoiceId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).AutoInclude();
        b.HasMany(x => x.Payments).WithOne().HasForeignKey("SalesInvoiceId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Payments).AutoInclude();
    }
}

internal sealed class SalesInvoiceLineConfiguration : IEntityTypeConfiguration<SalesInvoiceLine>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceLine> b)
    {
        b.ToTable("SalesInvoiceLines", "sales");
        b.Property(x => x.ProductName).HasMaxLength(300);
        b.Property(x => x.UnitName).HasMaxLength(50);
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.ProductId);
    }
}

internal sealed class SalesPaymentConfiguration : IEntityTypeConfiguration<SalesPayment>
{
    public void Configure(EntityTypeBuilder<SalesPayment> b) => b.ToTable("SalesPayments", "sales");
}

internal sealed class PurchaseReceiptConfiguration : IEntityTypeConfiguration<PurchaseReceipt>
{
    public void Configure(EntityTypeBuilder<PurchaseReceipt> b)
    {
        b.ToTable("PurchaseReceipts", "purchasing");
        b.Property(x => x.Number).HasMaxLength(30);
        b.HasIndex(x => x.Number).IsUnique().HasFilter("[Number] IS NOT NULL");
        b.HasIndex(x => new { x.SupplierId, x.ReceivedAt });
        b.Property(x => x.SupplierReference).HasMaxLength(100);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("PurchaseReceiptId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).AutoInclude();
    }
}

internal sealed class PurchaseReceiptLineConfiguration : IEntityTypeConfiguration<PurchaseReceiptLine>
{
    public void Configure(EntityTypeBuilder<PurchaseReceiptLine> b)
    {
        b.ToTable("PurchaseReceiptLines", "purchasing");
        b.Property(x => x.ProductName).HasMaxLength(300);
        b.Property(x => x.UnitName).HasMaxLength(50);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockItemConfiguration : IEntityTypeConfiguration<StockItem>
{
    public void Configure(EntityTypeBuilder<StockItem> b)
    {
        b.ToTable("StockItems", "inventory");
        b.HasIndex(x => x.ProductId).IsUnique();
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.ToTable("StockMovements", "inventory");
        b.HasIndex(x => new { x.ProductId, x.OccurredAt });
        b.HasIndex(x => x.SourceDocumentId);
        b.Property(x => x.SourceDocumentNumber).HasMaxLength(30);
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DebtItemConfiguration : IEntityTypeConfiguration<DebtItem>
{
    public void Configure(EntityTypeBuilder<DebtItem> b)
    {
        b.ToTable("DebtItems", "debts");
        b.HasIndex(x => new { x.PartyType, x.PartyId, x.IsVoided });
        b.HasIndex(x => x.SourceDocumentId);
        b.Property(x => x.SourceDocumentNumber).HasMaxLength(30);
        b.Property(x => x.Note).HasMaxLength(500);
    }
}

internal sealed class DebtPaymentConfiguration : IEntityTypeConfiguration<DebtPayment>
{
    public void Configure(EntityTypeBuilder<DebtPayment> b)
    {
        b.ToTable("DebtPayments", "debts");
        b.Property(x => x.Number).HasMaxLength(30);
        b.HasIndex(x => x.Number).IsUnique();
        b.HasIndex(x => new { x.PartyType, x.PartyId, x.PaidAt });
        b.Property(x => x.Note).HasMaxLength(500);
        b.HasMany(x => x.Allocations).WithOne().HasForeignKey("DebtPaymentId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Allocations).AutoInclude();
    }
}

internal sealed class DebtAllocationConfiguration : IEntityTypeConfiguration<DebtAllocation>
{
    public void Configure(EntityTypeBuilder<DebtAllocation> b)
    {
        b.ToTable("DebtAllocations", "debts");
        b.Property(x => x.DebtDocumentNumber).HasMaxLength(30);
        b.HasOne<DebtItem>().WithMany().HasForeignKey(x => x.DebtItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> b)
    {
        b.ToTable("Shifts", "cash");
        b.HasIndex(x => new { x.CashierId, x.Status });
        b.Property(x => x.VarianceNote).HasMaxLength(500);
        b.Property(x => x.CashCount).HasMaxLength(300).IsUnicode(false);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CashierId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Transactions).WithOne().HasForeignKey("ShiftId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Transactions).AutoInclude();
    }
}

internal sealed class CashTransactionConfiguration : IEntityTypeConfiguration<CashTransaction>
{
    public void Configure(EntityTypeBuilder<CashTransaction> b)
    {
        b.ToTable("CashTransactions", "cash");
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.DocumentNumber).HasMaxLength(30);
    }
}

internal sealed class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> b)
    {
        b.ToTable("DocumentSequences", "system");
        b.HasKey(x => new { x.Prefix, x.Year });
        b.Property(x => x.Prefix).HasMaxLength(10);
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        b.ToTable("AuditLog", "system");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).UseIdentityColumn();
        b.Property(x => x.UserName).HasMaxLength(100);
        b.Property(x => x.Action).HasMaxLength(100);
        b.Property(x => x.Details).HasMaxLength(4100);
        b.HasIndex(x => x.At);
    }
}

internal sealed class SalesReturnConfiguration : IEntityTypeConfiguration<SalesReturn>
{
    public void Configure(EntityTypeBuilder<SalesReturn> b)
    {
        b.ToTable("SalesReturns", "sales");
        b.Property(x => x.Number).HasMaxLength(30);
        b.HasIndex(x => x.Number).IsUnique();
        b.HasIndex(x => x.InvoiceId);
        b.HasIndex(x => x.ReturnedAt);
        b.Property(x => x.InvoiceNumber).HasMaxLength(30);
        b.Property(x => x.Reason).HasMaxLength(500);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SalesInvoice>().WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("SalesReturnId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).AutoInclude();
    }
}

internal sealed class SalesReturnLineConfiguration : IEntityTypeConfiguration<SalesReturnLine>
{
    public void Configure(EntityTypeBuilder<SalesReturnLine> b)
    {
        b.ToTable("SalesReturnLines", "sales");
        b.Property(x => x.ProductName).HasMaxLength(300);
        b.Property(x => x.UnitName).HasMaxLength(50);
        b.HasIndex(x => x.InvoiceLineId);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PurchaseReturnConfiguration : IEntityTypeConfiguration<PurchaseReturn>
{
    public void Configure(EntityTypeBuilder<PurchaseReturn> b)
    {
        b.ToTable("PurchaseReturns", "purchasing");
        b.Property(x => x.Number).HasMaxLength(30);
        b.HasIndex(x => x.Number).IsUnique();
        b.HasIndex(x => x.ReturnedAt);
        b.Property(x => x.ReceiptNumber).HasMaxLength(30);
        b.Property(x => x.Reason).HasMaxLength(500);
        b.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("PurchaseReturnId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).AutoInclude();
    }
}

internal sealed class PurchaseReturnLineConfiguration : IEntityTypeConfiguration<PurchaseReturnLine>
{
    public void Configure(EntityTypeBuilder<PurchaseReturnLine> b)
    {
        b.ToTable("PurchaseReturnLines", "purchasing");
        b.Property(x => x.ProductName).HasMaxLength(300);
        b.Property(x => x.UnitName).HasMaxLength(50);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockCountConfiguration : IEntityTypeConfiguration<StockCount>
{
    public void Configure(EntityTypeBuilder<StockCount> b)
    {
        b.ToTable("StockCounts", "inventory");
        b.Property(x => x.Number).HasMaxLength(30);
        b.HasIndex(x => x.Number).IsUnique();
        b.Property(x => x.Scope).HasMaxLength(200);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Ignore(x => x.CountedLines);
        b.Ignore(x => x.VarianceLines);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("StockCountId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).AutoInclude();
    }
}

internal sealed class StockCountLineConfiguration : IEntityTypeConfiguration<StockCountLine>
{
    public void Configure(EntityTypeBuilder<StockCountLine> b)
    {
        b.ToTable("StockCountLines", "inventory");
        b.Property(x => x.ProductCode).HasMaxLength(50);
        b.Property(x => x.ProductName).HasMaxLength(300);
        b.Property(x => x.BaseUnit).HasMaxLength(50);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Ignore(x => x.Variance);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class QuotationConfiguration : IEntityTypeConfiguration<Quotation>
{
    public void Configure(EntityTypeBuilder<Quotation> b)
    {
        b.ToTable("Quotations", "sales");
        b.Property(x => x.Number).HasMaxLength(30);
        b.HasIndex(x => x.Number).IsUnique();
        b.HasIndex(x => x.CreatedAt);
        b.Property(x => x.ContactName).HasMaxLength(200);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.Property(x => x.ConvertedInvoiceNumber).HasMaxLength(30);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("QuotationId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).AutoInclude();
    }
}

internal sealed class QuotationLineConfiguration : IEntityTypeConfiguration<QuotationLine>
{
    public void Configure(EntityTypeBuilder<QuotationLine> b)
    {
        b.ToTable("QuotationLines", "sales");
        b.Property(x => x.ProductName).HasMaxLength(300);
        b.Property(x => x.UnitName).HasMaxLength(50);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DeliveryNoteConfiguration : IEntityTypeConfiguration<DeliveryNote>
{
    public void Configure(EntityTypeBuilder<DeliveryNote> b)
    {
        b.ToTable("DeliveryNotes", "sales");
        b.Property(x => x.Number).HasMaxLength(30);
        b.HasIndex(x => x.Number).IsUnique();
        b.HasIndex(x => x.InvoiceId);
        b.HasIndex(x => new { x.Status, x.CreatedAt });
        b.Property(x => x.InvoiceNumber).HasMaxLength(30);
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.ReceiverName).HasMaxLength(200);
        b.Property(x => x.ReceiverPhone).HasMaxLength(30);
        b.Property(x => x.Vehicle).HasMaxLength(100);
        b.Property(x => x.DriverName).HasMaxLength(100);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.HasOne<SalesInvoice>().WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey("DeliveryNoteId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).AutoInclude();
    }
}

internal sealed class DeliveryLineConfiguration : IEntityTypeConfiguration<DeliveryLine>
{
    public void Configure(EntityTypeBuilder<DeliveryLine> b)
    {
        b.ToTable("DeliveryLines", "sales");
        b.Property(x => x.ProductName).HasMaxLength(300);
        b.Property(x => x.UnitName).HasMaxLength(50);
        b.HasIndex(x => x.ProductId);
    }
}
