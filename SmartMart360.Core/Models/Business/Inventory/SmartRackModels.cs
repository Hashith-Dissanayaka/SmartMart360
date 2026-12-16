using System;
using System.Collections.Generic;

namespace SmartMart360.Core.Models.Business.Inventory
{
    public class RackProduct
    {
        public int ProductId { get; set; }
        public string Name { get; set; } = "";
        public string Unit { get; set; } = "";
        public bool AllowsDecimal { get; set; }
        public bool Active { get; set; }
        public decimal WarehouseUsable { get; set; }
        public decimal WarehousePhysical { get; set; }
        public int AssignedRacks { get; set; }
        public string Display => $"{Name} ({Unit}) — usable {WarehouseUsable:0.###}";
    }
    public class SmartRack
    {
        public int RackId { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public int ProductId { get; set; }
        public string ProductName { get; set; } = "";
        public string Unit { get; set; } = "";
        public bool AllowsDecimal { get; set; }
        public bool Active { get; set; }
        public bool ProductActive { get; set; }
        public decimal Capacity { get; set; }
        public decimal RefillLevel { get; set; }
        public decimal Quantity { get; set; }
        public decimal Usable { get; set; }
        public decimal WarehouseUsable { get; set; }
        public decimal Restricted => Quantity - Usable;
        public decimal Space => Math.Max(0, Capacity - Quantity);
        public decimal FillPercent => Capacity <= 0 ? 0 : Math.Min(100, Quantity / Capacity * 100);
        public string FillLabel => $"{Quantity:0.###} / {Capacity:0.###} {Unit}";
        public string Status { get; set; } = "";
    }
    public class RackBatch
    {
        public int RackId { get; set; }
        public int BatchId { get; set; }
        public string BatchLabel => "B-" + BatchId.ToString("D6");
        public string SupplierBatch { get; set; } = "";
        public DateTime? Expiry { get; set; }
        public string ExpiryLabel => Expiry?.ToString("dd/MM/yyyy") ?? "—";
        public decimal Quantity { get; set; }
        public string Status { get; set; } = "";
    }
    public class RackTransfer
    {
        public int RackId { get; set; }
        public int TransferId { get; set; }
        public string Reference => "RT-" + TransferId.ToString("D6");
        public string Direction { get; set; } = "";
        public decimal Quantity { get; set; }
        public string RecordedBy { get; set; } = "";
        // Derived from the original per-batch movements, not the rack's current product.
        public string ProductLabel { get; set; } = "Unknown";
        public DateTime Date { get; set; }
    }
    public class RackSnapshot
    {
        public List<RackProduct> Products { get; } = new();
        public List<SmartRack> Racks { get; } = new();
        public List<RackBatch> Batches { get; } = new();
        public List<RackTransfer> Transfers { get; } = new();
    }
}
