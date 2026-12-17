using System;

namespace SmartMart360.Core.Models.Business.Purchasing
{
    public class Supplier
    {
        public int SupplierId { get; set; }
        public string SupplierName { get; set; } = "";
        public string? ContactPerson { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Address { get; set; }
        public string? TaxRegistrationNumber { get; set; }
        public int DefaultCreditDays { get; set; } = 0;
        public string? Notes { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
