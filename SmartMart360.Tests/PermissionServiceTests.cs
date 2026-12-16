using Xunit;
using SmartMart360.Core.Services;

namespace SmartMart360.Tests
{
    public class PermissionServiceTests
    {
        // Expected permissions:
        // Page, Admin, Manager, Cashier, Stock Keeper

        [Theory]

        // Common pages

        [InlineData("Dashboard", true, true, true, true)]
        [InlineData("Notifications", true, true, true, true)]
        [InlineData("Settings", true, true, true, true)]


        // System administration

        [InlineData("User Management", true, false, false, false)]


        // Sales and customers

        [InlineData("Point of Sale", false, true, true, false)]
        [InlineData("Sales History", false, true, true, false)]
        [InlineData("Returns & Refunds", false, true, true, false)]
        [InlineData("Customers & Loyalty", false, true, true, false)]
        [InlineData("Promotions", false, true, true, false)]
        [InlineData("Cashier Shifts", false, true, true, false)]


        // Products and inventory

        [InlineData("Products", false, true, true, true)]
        [InlineData("Categories", false, true, false, true)]
        [InlineData("Brands", false, true, false, true)]
        [InlineData("Units", false, true, false, true)]
        [InlineData("Warehouse", false, true, false, true)]
        [InlineData("Stock Batches", false, true, false, true)]
        [InlineData("Stock Movements", false, true, false, true)]
        [InlineData("Expiry Management", false, true, false, true)]
        [InlineData("Batch Recall", false, true, false, true)]
        [InlineData("Slow-Moving & Dead Stock", false, true, false, true)]


        // Smart racks

        [InlineData("Smart Racks", false, true, false, true)]


        // Purchasing

        [InlineData("Suppliers", false, true, false, true)]
        [InlineData("Purchase Orders", false, true, false, true)]
        [InlineData("Goods Received Notes", false, true, false, true)]
        [InlineData("Supplier Payments", false, true, false, false)]


        // Finance and insights

        [InlineData("Expenses", false, true, false, false)]
        [InlineData("Cashier Monitoring", false, true, false, false)]


        // Reports

        [InlineData("Reports", true, true, false, true)]

        public void PagePermissionsAreCorrect(
            string pageTitle,
            bool adminAllowed,
            bool managerAllowed,
            bool cashierAllowed,
            bool stockKeeperAllowed)
        {
            // Act

            bool adminActual =
                PermissionService.CanAccess(
                    "Admin", pageTitle);

            bool managerActual =
                PermissionService.CanAccess(
                    "Manager", pageTitle);

            bool cashierActual =
                PermissionService.CanAccess(
                    "Cashier", pageTitle);

            bool stockKeeperActual =
                PermissionService.CanAccess(
                    "Stock Keeper", pageTitle);


            // Assert

            Assert.Equal(adminAllowed, adminActual);

            Assert.Equal(managerAllowed, managerActual);

            Assert.Equal(cashierAllowed, cashierActual);

            Assert.Equal(
                stockKeeperAllowed, stockKeeperActual);
        }


        // Invalid roles and invalid pages must be denied

        [Theory]

        // Invalid roles

        [InlineData("Unknown Role", "Dashboard")]
        [InlineData("", "Dashboard")]
        [InlineData("admin", "Dashboard")]
        [InlineData("Admin ", "Dashboard")]


        // Unknown pages

        [InlineData("Admin", "Unknown Page")]
        [InlineData("Manager", "Unknown Page")]
        [InlineData("Cashier", "Unknown Page")]
        [InlineData("Stock Keeper", "Unknown Page")]


        // Invalid page names

        [InlineData("Manager", "")]
        [InlineData("Manager", " ")]
        [InlineData("Manager", "dashboard")]
        [InlineData("Manager", "Dashboard ")]

        public void InvalidInputsReturnFalse(
            string role,
            string pageTitle)
        {
            // Act

            bool actual =
                PermissionService.CanAccess(
                    role, pageTitle);


            // Assert

            Assert.False(actual);
        }
    }
}