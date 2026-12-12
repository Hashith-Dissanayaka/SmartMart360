using System;

namespace SmartMart360.Core.Models.Business.Products
{
    public class ProductPriceHistory
    {
        public long HistoryId { get; set; }
        public decimal OldReferenceCost { get; set; }
        public decimal NewReferenceCost { get; set; }
        public decimal OldSellingPrice { get; set; }
        public decimal NewSellingPrice { get; set; }
        public string ChangedBy { get; set; } = "";
        public string Reason { get; set; } = "";
        public DateTime ChangedAt { get; set; }
    }
}
