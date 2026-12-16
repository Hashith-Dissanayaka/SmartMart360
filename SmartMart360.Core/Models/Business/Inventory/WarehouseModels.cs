using System;
using System.Collections.Generic;

namespace SmartMart360.Core.Models.Business.Inventory
{
    public class WarehouseProduct
    {
        public int ProductId { get; set; }
        public string ProductName { get; set; } = "";
        public string Barcode { get; set; } = "";
        public string Unit { get; set; } = "";
        public bool IsActive { get; set; }
        public decimal Minimum { get; set; }
        public decimal Quantity { get; set; }
        public decimal InDateQuantity { get; set; }
        public decimal RestrictedQuantity => Quantity - InDateQuantity;
        public int BatchCount { get; set; }
        public string Status { get; set; } = "";
        public string ProductStatus => IsActive ? "Active" : "Inactive";
    }

    public class WarehouseBatch
    {
        public int BatchId { get; set; }
        public int ProductId { get; set; }
        public string ProductName { get; set; } = "";
        public string Barcode { get; set; } = "";
        public string Unit { get; set; } = "";
        public string SupplierBatch { get; set; } = "";
        public string GrnNumber { get; set; } = "";
        public string Supplier { get; set; } = "";
        public DateTime ReceivedDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public bool TracksExpiry { get; set; }
        public bool IsActive { get; set; }
        public decimal InitialQuantity { get; set; }
        public decimal Quantity { get; set; }
        public int? DaysRemaining { get; set; }
        public string ExpiryStatus { get; set; } = "";
        public bool IsRecalled { get; set; }
        public int LastControlEventId { get; set; }
        public bool IsExpiryRestricted => ExpiryStatus == "Expired" || ExpiryStatus == "Expires today" || ExpiryStatus == "Missing expiry";
        public string StockStatus => IsRecalled ? "Recalled" : Quantity > 0 ? "In stock" : "Depleted";
        public string RecallStatus => IsRecalled ? "Recalled" : "Not recalled";
        public string BatchLabel => "B-" + BatchId.ToString("D6");
        public string ExpiryDisplay => ExpiryDate?.ToString("dd/MM/yyyy") ?? "—";
        public string DaysDisplay => DaysRemaining?.ToString() ?? "—";
        public bool IsRestricted => IsRecalled || IsExpiryRestricted;
    }

    public class WarehouseMovement
    {
        public long MovementId { get; set; }
        public int BatchId { get; set; }
        public string BatchLabel => "B-" + BatchId.ToString("D6");
        public string ProductName { get; set; } = "";
        public string Barcode { get; set; } = "";
        public string Unit { get; set; } = "";
        public string MovementType { get; set; } = "";
        public decimal Quantity { get; set; }
        public string Reference { get; set; } = "";
        public string RecordedBy { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    public class StockControlEvent
    {
        public int EventId { get; set; }
        public int BatchId { get; set; }
        public string Action { get; set; } = "";
        public decimal Before { get; set; }
        public decimal After { get; set; }
        public string Reason { get; set; } = "";
        public string RecordedBy { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    public class WarehouseSnapshot
    {
        public DateTime AsOfDate { get; set; }
        public List<WarehouseProduct> Products { get; } = new();
        public List<WarehouseBatch> Batches { get; } = new();
        public List<WarehouseMovement> Movements { get; } = new();
        public List<StockControlEvent> ControlEvents { get; } = new();
    }
}
