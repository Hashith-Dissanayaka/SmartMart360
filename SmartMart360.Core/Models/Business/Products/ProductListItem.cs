namespace SmartMart360.Core.Models.Business.Products
{
    // List rows have the product properties and readable master data names.
    // Images are loaded separately when opening product details.
    public class ProductListItem : Product
    {
        public string CategoryName { get; set; } = "";
        public string BrandName { get; set; } = "";
        public string UnitName { get; set; } = "";
        public string UnitSymbol { get; set; } = "";
        public bool AllowsDecimal { get; set; }
        public bool HasImage { get; set; }
    }
}
