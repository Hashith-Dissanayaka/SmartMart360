using System;
using System.Collections.Generic;

namespace SmartMart360.Core.Models.Business.Purchasing
{
    public class BillableReceipt
    {
        public int GrnId { get; set; }
        public int SupplierId { get; set; }
        public string SupplierName { get; set; } = "";
        public string GrnNumber { get; set; } = "";
        public string PoNumber { get; set; } = "";
        public string InvoiceReference { get; set; } = "";
        public DateTime ReceivedDate { get; set; }
        public int CreditDays { get; set; }
        public decimal AcceptedTotal { get; set; }
    }
    public class SupplierInvoice
    {
        public int InvoiceId { get; set; }
        public string SupplierName { get; set; } = "";
        public string InvoiceNumber { get; set; } = "";
        public DateTime InvoiceDate { get; set; }
        public DateTime DueDate { get; set; }
        public int CreditDays { get; set; }
        public decimal InvoiceTotal { get; set; }
        public decimal PaidTotal { get; set; }
        public decimal Outstanding => InvoiceTotal - PaidTotal;
        public bool IsOverdue => Outstanding > 0 && DueDate.Date < DateTime.Today;
        public string Status => Outstanding == 0 ? "Paid" : PaidTotal == 0 ? "Unpaid" : "Partially paid";
        public string DueStatus => IsOverdue ? "Overdue" : Outstanding == 0 ? "Settled" : "Not overdue";
        public string GrnNumbers { get; set; } = "";
    }
    public class SupplierPayment
    {
        public int InvoiceId { get; set; }
        public string Reference { get; set; } = "";
        public DateTime PaymentDate { get; set; }
        public string Method { get; set; } = "";
        public decimal Amount { get; set; }
        public string RecordedBy { get; set; } = "";
    }
    public class SupplierPaymentSnapshot
    {
        public List<BillableReceipt> Receipts { get; } = new();
        public List<SupplierInvoice> Invoices { get; } = new();
        public List<SupplierPayment> Payments { get; } = new();
    }
}
