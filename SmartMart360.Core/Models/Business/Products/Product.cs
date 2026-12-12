using System;

namespace SmartMart360.Core.Models.Business.Products
{
    public class Product
    {
        public int ProductId { get; set; }
        public string ProductName { get; set; } = "";
        public string Barcode { get; set; } = "";
        public int CategoryId { get; set; }
        public int? BrandId { get; set; }
        public int BaseUnitId { get; set; }
        public string? Description { get; set; }
        public byte[]? ProductImage { get; set; }
        public decimal ReferenceUnitCost { get; set; }
        public decimal SellingPrice { get; set; }
        public decimal MinimumStockLevel { get; set; }
        public bool TracksExpiry { get; set; } = true;
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
