using System;

namespace SmartMart360.Core.Services.Business.Inventory
{
    public static class WarehouseRules
    {
        public const int ExpiryWarningDays = 30;

        public static bool CanAccess(string role)
        {
            return role == "Manager" || role == "Stock Keeper";
        }

        public static string ExpiryStatus(bool tracksExpiry, DateTime? expiry, DateTime today)
        {
            if (!expiry.HasValue) return tracksExpiry ? "Missing expiry" : "No expiry";
            int days = (expiry.Value.Date - today.Date).Days;
            if (days < 0) return "Expired";
            if (days == 0) return "Expires today";
            if (days <= ExpiryWarningDays) return "Expiring soon";
            return "In date";
        }

        public static bool IsRestricted(bool tracksExpiry, DateTime? expiry, DateTime today)
        {
            string status = ExpiryStatus(tracksExpiry, expiry, today);
            return status == "Expired" || status == "Expires today" || status == "Missing expiry";
        }

        // Warehouse-only balance. Does not include future rack inventory.
        public static string StockStatus(bool active, decimal physical, decimal inDate, decimal minimum)
        {
            if (!active) return "Inactive";
            if (physical <= 0) return "Out of stock";
            if (inDate <= 0) return "Restricted";
            if (inDate <= minimum) return "Low stock";
            return "In stock";
        }
    }
}
