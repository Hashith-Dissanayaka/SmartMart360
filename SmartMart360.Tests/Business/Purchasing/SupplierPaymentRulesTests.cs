using System;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using Xunit;
namespace SmartMart360.Tests.Business.Purchasing
{
    public class SupplierPaymentRulesTests
    {
        private static readonly DateTime Today = new(2026, 12, 16);
        private static BillableReceipt Receipt(int id = 1, int supplier = 1, int credit = 30, decimal total = 1000m, string reference = "INV-1") => new() { GrnId = id, SupplierId = supplier, CreditDays = credit, AcceptedTotal = total, InvoiceReference = reference };
        private static SupplierInvoice Invoice(decimal paid = 0m) => new() { InvoiceDate = Today.AddDays(-2), InvoiceTotal = 1000m, PaidTotal = paid };
        [Theory]
        [InlineData("Manager", true)]
        [InlineData("Stock Keeper", false)]
        [InlineData("Admin", false)]
        [InlineData("Cashier", false)]
        public void Access(string role, bool expected) => Assert.Equal(expected, SupplierPaymentRules.CanAccess(role));
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void MissingReference(string? value) => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.Reference(value));
        [Fact] public void TrimReference() => Assert.Equal("ABC", SupplierPaymentRules.Reference(" ABC "));
        [Fact] public void LongReference() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.Reference(new string('a', 101)));
        [Fact] public void ValidInvoice() => Assert.Equal(Today.AddDays(30), SupplierPaymentRules.ValidateInvoice(new[] { Receipt() }, "INV-1", Today, 1000m, Today));
        [Fact] public void SameDayCredit() => Assert.Equal(Today, SupplierPaymentRules.ValidateInvoice(new[] { Receipt(credit: 0) }, "INV-1", Today, 1000m, Today));
        [Fact] public void MultipleReceipts() => Assert.Equal(Today.AddDays(30), SupplierPaymentRules.ValidateInvoice(new[] { Receipt(), Receipt(2) }, "INV-1", Today, 2000m, Today));
        [Fact] public void DuplicateReceiptBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidateInvoice(new[] { Receipt(), Receipt() }, "INV-1", Today, 2000m, Today));
        [Fact] public void MixedSuppliersBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidateInvoice(new[] { Receipt(), Receipt(2, 2) }, "INV-1", Today, 2000m, Today));
        [Fact] public void MixedTermsBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidateInvoice(new[] { Receipt(), Receipt(2, credit: 15) }, "INV-1", Today, 2000m, Today));
        [Fact] public void InvoiceMismatchBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidateInvoice(new[] { Receipt() }, "INV-1", Today, 999m, Today));
        [Fact] public void ReferenceMismatchBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidateInvoice(new[] { Receipt() }, "INV-2", Today, 1000m, Today));
        [Fact] public void NoReceiptsBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidateInvoice(Array.Empty<BillableReceipt>(), "INV-1", Today, 1000m, Today));
        [Fact] public void FutureInvoiceBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidateInvoice(new[] { Receipt() }, "INV-1", Today.AddDays(1), 1000m, Today));
        [Fact] public void AllRejectedReceiptBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidateInvoice(new[] { Receipt(total: 0m) }, "INV-1", Today, 1000m, Today));
        [Fact] public void ZeroMoneyBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.CheckMoney(0m));
        [Fact] public void NegativeMoneyBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.CheckMoney(-1m));
        [Fact] public void ExcessPrecisionBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.CheckMoney(1.001m));
        [Fact] public void PartialPaymentValid() => SupplierPaymentRules.ValidatePayment(Invoice(), 500m, "PAY-1", "Cash", Today, Today);
        [Fact] public void FullRemainingPaymentValid() => SupplierPaymentRules.ValidatePayment(Invoice(500m), 500m, "PAY-2", "Bank Transfer", Today, Today);
        [Fact] public void OverpaymentBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidatePayment(Invoice(500m), 501m, "PAY-2", "Cash", Today, Today));
        [Fact] public void PaidInvoiceBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidatePayment(Invoice(1000m), 1m, "PAY-2", "Cash", Today, Today));
        [Fact] public void FuturePaymentBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidatePayment(Invoice(), 1m, "PAY-1", "Cash", Today.AddDays(1), Today));
        [Fact] public void BeforeInvoiceBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidatePayment(Invoice(), 1m, "PAY-1", "Cash", Today.AddDays(-3), Today));
        [Fact] public void InvalidMethodBlocked() => Assert.Throws<InvalidOperationException>(() => SupplierPaymentRules.ValidatePayment(Invoice(), 1m, "PAY-1", "Unknown", Today, Today));
        [Fact] public void StatusAndOutstanding() { var i = Invoice(500m); Assert.Equal(500m, i.Outstanding); Assert.Equal("Partially paid", i.Status); i.PaidTotal = 1000m; Assert.Equal("Paid", i.Status); }
        [Fact] public void OverdueOnlyWithBalance() { var i = Invoice(); i.DueDate = DateTime.Today.AddDays(-1); Assert.True(i.IsOverdue); i.PaidTotal = 1000m; Assert.False(i.IsOverdue); }
    }
}
