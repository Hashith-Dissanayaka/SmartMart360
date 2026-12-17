namespace SmartMart360.Core.Services
{
    public static class PermissionService
    {
        // Check whether a role can access a page

        public static bool CanAccess(
            string role,
            string pageTitle)
        {
            // Pages available to all valid roles

            bool commonPage = pageTitle is
                "Dashboard" or
                "Notifications" or
                "Settings";


            switch (role)
            {
                // System administration

                case "Admin":

                    return commonPage ||
                        (pageTitle is
                            "User Management" or
                            "Reports");


                // Supermarket business operations

                case "Manager":

                    return commonPage ||
                        (pageTitle is
                            "Point of Sale" or
                            "Sales History" or
                            "Returns & Refunds" or
                            "Customers & Loyalty" or
                            "Promotions" or
                            "Cashier Shifts" or
                            "Products" or
                            "Categories" or
                            "Brands" or
                            "Units" or
                            "Warehouse" or
                            "Stock Batches" or
                            "Stock Movements" or
                            "Expiry Management" or
                            "Batch Recall" or
                            "Slow-Moving & Dead Stock" or
                            "Smart Racks" or
                            "Suppliers" or
                            "Purchase Orders" or
                            "Goods Received Notes" or
                            "Supplier Payments" or
                            "Expenses" or
                            "Cashier Monitoring" or
                            "Reports");


                // Cashier operations

                case "Cashier":

                    return commonPage ||
                        (pageTitle is
                            "Point of Sale" or
                            "Sales History" or
                            "Returns & Refunds" or
                            "Customers & Loyalty" or
                            "Promotions" or
                            "Cashier Shifts" or
                            "Products");


                // Warehouse and stock operations

                case "Stock Keeper":

                    return commonPage ||
                        (pageTitle is
                            "Products" or
                            "Categories" or
                            "Brands" or
                            "Units" or
                            "Warehouse" or
                            "Stock Batches" or
                            "Stock Movements" or
                            "Expiry Management" or
                            "Batch Recall" or
                            "Slow-Moving & Dead Stock" or
                            "Smart Racks" or
                            "Suppliers" or
                            "Purchase Orders" or
                            "Goods Received Notes" or
                            "Reports");


                // Deny access for unknown roles

                default:

                    return false;
            }
        }
    }
}