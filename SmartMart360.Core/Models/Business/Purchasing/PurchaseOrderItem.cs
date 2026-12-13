namespace SmartMart360.Core.Models.Business.Purchasing
{
    public class PurchaseOrderItem
    {
        public int PurchaseOrderItemId { get; set; }
        public int PurchaseOrderId { get; set; }
        public int ProductId { get; set; }
        public int PurchaseUnitId { get; set; }
        public string ProductNameSnapshot { get; set; } = "";
        public string BarcodeSnapshot { get; set; } = "";
        public string PurchaseUnitSnapshot { get; set; } = "";
        public string BaseUnitSnapshot { get; set; } = "";
        public bool PurchaseAllowsDecimal { get; set; }
        public bool BaseAllowsDecimal { get; set; }
        public decimal ConversionFactor { get; set; }
        public decimal OrderedQuantity { get; set; }
        public decimal OrderedBaseQuantity { get; set; }
        public decimal ReferencePurchaseCost { get; set; }
        public decimal OrderPurchaseCost { get; set; }
        public string? PriceChangeReason { get; set; }
        public decimal LineTotal { get; set; }
    }
}
