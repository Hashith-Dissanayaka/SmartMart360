using System;

namespace SmartMart360.Core.Models.Business.Products
{
    public class ProductPurchaseUnit
    {
        public int PurchaseUnitId { get; set; }
        public int ProductId { get; set; }
        public int UnitId { get; set; }
        public decimal BaseQuantity { get; set; }
        public decimal ReferencePurchaseCost { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
