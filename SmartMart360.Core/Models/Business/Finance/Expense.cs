using System;

namespace SmartMart360.Core.Models.Business.Finance
{
    public class Expense
    {
        public int ExpenseId { get; set; }
        public string ExpenseNumber { get; set; } = "";
        public string Category { get; set; } = "";
        public decimal Amount { get; set; }
        public DateTime ExpenseDate { get; set; }
        public string Description { get; set; } = "";
        public string PaymentMethod { get; set; } = "";
        public string? PaymentReference { get; set; }
        public string Status { get; set; } = "Active";
        public int CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public int? LastEditedBy { get; set; }
        public DateTime? LastEditedAt { get; set; }
        public string? LastEditReason { get; set; }
        public string? VoidReason { get; set; }
        public int? VoidedBy { get; set; }
        public DateTime? VoidedAt { get; set; }
        public int Revision { get; set; } = 1;
        public bool IsActive { get { return Status == "Active"; } }
    }
}
