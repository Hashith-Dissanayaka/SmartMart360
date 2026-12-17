namespace SmartMart360.Core.Models.Business.Products
{
    public class ProductLookup
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Symbol { get; set; } = "";
        public bool AllowsDecimal { get; set; }
        public bool IsActive { get; set; }
    }
}
