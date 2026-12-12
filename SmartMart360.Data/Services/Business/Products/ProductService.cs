using System;
using System.Collections.Generic;
using System.Data;
using MySqlConnector;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Products;
using SmartMart360.Core.Services.Business.Products;
using SmartMart360.Data.Database;
using SmartMart360.Data.Repositories.Business.Products;

namespace SmartMart360.Data.Services.Business.Products
{
    public class ProductService
    {
        private readonly ProductRepository repository = new ProductRepository();

        // Check the authenticated user's current database role and status on every operation.
        private void CheckAccess(User currentUser, bool write,
            MySqlConnection con, MySqlTransaction transaction)
        {
            if (!currentUser.IsActive || currentUser.UserId <= 0)
                throw new InvalidOperationException("Sign in with an active account.");
            string query = "SELECT role, is_active FROM users WHERE user_id = @id";
            if (write)
                query += " FOR UPDATE";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", currentUser.UserId);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (!reader.Read() || !reader.GetBoolean("is_active") || reader.GetString("role") != currentUser.Role)
                throw new InvalidOperationException("Your account has changed. Sign in again.");
            string role = reader.GetString("role");
            if (write && role != "Manager")
                throw new InvalidOperationException("Only a Manager can modify products.");
            if (role != "Manager" && role != "Stock Keeper" && role != "Cashier")
                throw new InvalidOperationException("You do not have access to products.");
        }

        public bool CanManageProducts(User currentUser)
        {
            return currentUser.IsActive && currentUser.Role == "Manager";
        }

        // Read-only preflight. Add/Update still enforce uniqueness inside the write transaction.
        public bool ProductBarcodeExists(User currentUser, string barcode, int excludedId)
        {
            if (string.IsNullOrWhiteSpace(barcode) || barcode.Trim().Length > 80)
                throw new ArgumentException("Enter a barcode of up to 80 characters.");
            if (!CanManageProducts(currentUser) || excludedId < 0)
                throw new InvalidOperationException("Only a Manager can check barcodes for editing.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            bool exists = repository.BarcodeExists(barcode.Trim(), excludedId, con, transaction);
            transaction.Commit();
            return exists;
        }

        // Advisory check. A matching name and brand does not prevent saving.
        public bool ProductNameAndBrandExists(User currentUser, string name, int? brandId, int excludedId)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 150)
                throw new ArgumentException("Enter a product name of up to 150 characters.");
            if (!CanManageProducts(currentUser) || excludedId < 0)
                throw new InvalidOperationException("Only a Manager can check product names for editing.");
            if (brandId.HasValue && brandId.Value <= 0)
                throw new ArgumentException("Invalid brand ID.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            bool exists = repository.NameAndBrandExists(name.Trim(), brandId, excludedId, con, transaction);
            transaction.Commit();
            return exists;
        }

        public bool CanViewCosts(User currentUser)
        {
            return currentUser.IsActive && (currentUser.Role == "Manager" || currentUser.Role == "Stock Keeper");
        }

        public List<ProductListItem> GetProducts(User currentUser)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            List<ProductListItem> products = repository.GetProducts(CanViewCosts(currentUser), con, transaction);
            transaction.Commit();
            return products;
        }

        public Dictionary<int, byte[]> GetProductImages(User currentUser, List<int> productIds)
        {
            // The grid requests at most 24 images at a time.
            if (productIds == null || productIds.Count > 24)
                throw new ArgumentException("Select up to 24 products.");
            List<int> ids = new List<int>();
            foreach (int id in productIds)
            {
                if (id <= 0) throw new ArgumentException("Invalid product ID.");
                if (!ids.Contains(id)) ids.Add(id);
            }
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            Dictionary<int, byte[]> images = repository.GetProductImages(ids, con, transaction);
            transaction.Commit();
            return images;
        }

        public Product GetProduct(User currentUser, int productId)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            Product? product = repository.GetProduct(productId, CanViewCosts(currentUser), false, con, transaction);
            if (product == null)
                throw new InvalidOperationException("Product not found. Refresh the list.");
            transaction.Commit();
            return product;
        }

        public List<ProductPurchaseUnit> GetPurchaseUnits(User currentUser, int productId)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            if (!CanViewCosts(currentUser))
                throw new InvalidOperationException("You do not have access to purchase costs.");
            List<ProductPurchaseUnit> units = repository.GetPurchaseUnits(productId, false, con, transaction);
            transaction.Commit();
            return units;
        }

        public List<ProductLookup> GetCategories(User currentUser, bool activeOnly = true)
        {
            return GetLookups(currentUser, "Category", activeOnly);
        }

        public List<ProductLookup> GetBrands(User currentUser, bool activeOnly = true)
        {
            return GetLookups(currentUser, "Brand", activeOnly);
        }

        public List<ProductLookup> GetUnits(User currentUser, bool activeOnly = true)
        {
            return GetLookups(currentUser, "Unit", activeOnly);
        }

        private List<ProductLookup> GetLookups(User currentUser, string kind, bool activeOnly)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            List<ProductLookup> items = repository.GetLookups(kind, activeOnly, con, transaction);
            transaction.Commit();
            return items;
        }

        private ProductLookup CheckLookup(string kind, int id, bool requireActive,
            MySqlConnection con, MySqlTransaction transaction)
        {
            ProductLookup? item = repository.GetLookupForUpdate(kind, id, con, transaction);
            if (item == null || (requireActive && !item.IsActive))
                throw new InvalidOperationException("Select a valid active " + kind.ToLowerInvariant() + ".");
            return item;
        }

        private void CheckValidation(string error)
        {
            if (error != "")
                throw new InvalidOperationException(error);
        }

        private ProductPurchaseUnit? FindPurchaseUnit(List<ProductPurchaseUnit> units, int id)
        {
            foreach (ProductPurchaseUnit unit in units)
            {
                if (unit.PurchaseUnitId == id)
                    return unit;
            }
            return null;
        }

        private void ValidateProductAndUnits(Product product, List<ProductPurchaseUnit> purchaseUnits,
            Product? original, List<ProductPurchaseUnit> originalUnits, bool requireActive,
            MySqlConnection con, MySqlTransaction transaction)
        {
            // Existing inactive references may be retained; new selections must be active.
            CheckLookup("Category", product.CategoryId, original == null || original.CategoryId != product.CategoryId || requireActive, con, transaction);
            if (product.BrandId.HasValue)
                CheckLookup("Brand", product.BrandId.Value, original == null || original.BrandId != product.BrandId || requireActive, con, transaction);
            ProductLookup baseUnit = CheckLookup("Unit", product.BaseUnitId,
                original == null || requireActive || original.BaseUnitId != product.BaseUnitId, con, transaction);
            CheckValidation(ProductValidationService.ValidateProduct(product, baseUnit.AllowsDecimal));
            if (original != null)
            {
                // Conservative restrictions until historical inventory checks are available.
                if (original.BaseUnitId != product.BaseUnitId)
                    throw new InvalidOperationException("Base unit cannot be changed after registration.");
                if (original.TracksExpiry != product.TracksExpiry)
                    throw new InvalidOperationException("Expiry tracking cannot be changed after registration yet.");
            }
            if (repository.BarcodeExists(product.Barcode.Trim(), product.ProductId, con, transaction))
                throw new InvalidOperationException("This barcode is already registered.");

            bool hasActivePurchaseUnit = false;
            for (int i = 0; i < purchaseUnits.Count; i++)
            {
                ProductPurchaseUnit unit = purchaseUnits[i];
                if (unit.PurchaseUnitId < 0)
                    throw new InvalidOperationException("Invalid purchase unit ID.");
                ProductPurchaseUnit? existing = null;
                if (unit.PurchaseUnitId > 0)
                {
                    existing = FindPurchaseUnit(originalUnits, unit.PurchaseUnitId);
                    if (existing == null)
                        throw new InvalidOperationException("Purchase unit does not belong to this product.");
                    if (existing.UnitId != unit.UnitId || existing.BaseQuantity != unit.BaseQuantity)
                        throw new InvalidOperationException("Deactivate the old purchase configuration and add a new one instead of changing its unit or conversion factor.");
                }
                CheckValidation(ProductValidationService.ValidatePurchaseUnit(unit, baseUnit.AllowsDecimal));
                ProductLookup purchaseUnit = CheckLookup("Unit", unit.UnitId,
                    existing == null || (unit.IsActive && !existing.IsActive), con, transaction);
                if (unit.IsActive && purchaseUnit.IsActive)
                    hasActivePurchaseUnit = true;
                for (int j = 0; j < i; j++)
                {
                    ProductPurchaseUnit other = purchaseUnits[j];
                    if ((unit.PurchaseUnitId > 0 && unit.PurchaseUnitId == other.PurchaseUnitId) ||
                        (unit.UnitId == other.UnitId && unit.BaseQuantity == other.BaseQuantity))
                        throw new InvalidOperationException("Duplicate purchase configuration. Reactivate the existing configuration if needed.");
                }
            }
            // Full edit list must include inactive configurations too. Never delete history.
            foreach (ProductPurchaseUnit existing in originalUnits)
            {
                if (FindPurchaseUnit(purchaseUnits, existing.PurchaseUnitId) == null)
                    throw new InvalidOperationException("Purchase configurations cannot be removed. Deactivate them instead, or refresh the product.");
            }
            if ((original == null || original.IsActive || requireActive) && !hasActivePurchaseUnit)
                throw new InvalidOperationException("At least one active purchase configuration is required. Use the base unit with factor 1 for direct purchases.");
        }

        public int AddProduct(User currentUser, Product product, List<ProductPurchaseUnit> purchaseUnits)
        {
            if (product.ProductId != 0 || !product.IsActive)
                throw new InvalidOperationException("A new product must have no ID and be active.");
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            try
            {
                CheckAccess(currentUser, true, con, transaction);
                ValidateProductAndUnits(product, purchaseUnits, null, new List<ProductPurchaseUnit>(), true, con, transaction);
                int productId = repository.AddProduct(product, con, transaction);
                foreach (ProductPurchaseUnit unit in purchaseUnits)
                    repository.AddPurchaseUnit(productId, unit, con, transaction);
                transaction.Commit();
                return productId;
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                throw new InvalidOperationException("A duplicate barcode or purchase configuration already exists.", ex);
            }
            // Disposing an uncommitted transaction rolls back all writes.
        }

        public void UpdateProduct(User currentUser, Product product, List<ProductPurchaseUnit> purchaseUnits,
            decimal expectedCost, decimal expectedPrice, string priceReason)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            try
            {
                CheckAccess(currentUser, true, con, transaction);
                Product? original = repository.GetProduct(product.ProductId, true, true, con, transaction);
                if (original == null)
                    throw new InvalidOperationException("Product not found. Refresh the list.");
                CheckExpectedPrices(original, expectedCost, expectedPrice);
                bool priceChanged = original.ReferenceUnitCost != product.ReferenceUnitCost || original.SellingPrice != product.SellingPrice;
                if (priceChanged) CheckValidation(ProductValidationService.ValidatePriceChangeReason(priceReason));
                if (product.IsActive != original.IsActive)
                    throw new InvalidOperationException("Product status has changed. Refresh or use the status action.");
                List<ProductPurchaseUnit> originals = repository.GetPurchaseUnits(product.ProductId, true, con, transaction);
                ValidateProductAndUnits(product, purchaseUnits, original, originals, false, con, transaction);
                repository.UpdateProduct(product, con, transaction);
                if (priceChanged)
                    repository.AddPriceHistory(original, product.ReferenceUnitCost, product.SellingPrice,
                        currentUser.UserId, priceReason, con, transaction);
                foreach (ProductPurchaseUnit unit in purchaseUnits)
                {
                    if (unit.PurchaseUnitId == 0)
                        repository.AddPurchaseUnit(product.ProductId, unit, con, transaction);
                    else
                        repository.UpdatePurchaseUnit(product.ProductId, unit, con, transaction);
                }
                transaction.Commit();
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                throw new InvalidOperationException("A duplicate barcode or purchase configuration already exists.", ex);
            }
        }

        private void CheckExpectedPrices(Product original, decimal expectedCost, decimal expectedPrice)
        {
            if (original.ReferenceUnitCost != expectedCost || original.SellingPrice != expectedPrice)
                throw new InvalidOperationException("Prices have changed since this form opened. Close and reopen the product.");
        }

        public bool UpdatePrices(User currentUser, int productId, decimal expectedCost,
            decimal expectedPrice, decimal newCost, decimal newPrice, string reason)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, true, con, transaction);
            Product? original = repository.GetProduct(productId, true, true, con, transaction);
            if (original == null) throw new InvalidOperationException("Product not found. Refresh the list.");
            CheckExpectedPrices(original, expectedCost, expectedPrice);
            CheckValidation(ProductValidationService.ValidatePricing(newCost, newPrice));
            if (original.ReferenceUnitCost == newCost && original.SellingPrice == newPrice)
            {
                transaction.Commit();
                return false;
            }
            CheckValidation(ProductValidationService.ValidatePriceChangeReason(reason));
            repository.UpdatePrices(productId, newCost, newPrice, con, transaction);
            repository.AddPriceHistory(original, newCost, newPrice, currentUser.UserId, reason, con, transaction);
            transaction.Commit();
            return true;
        }

        public List<ProductPriceHistory> GetPriceHistory(User currentUser, int productId)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, false, con, transaction);
            if (!CanManageProducts(currentUser))
                throw new InvalidOperationException("Only a Manager can view price history.");
            List<ProductPriceHistory> history = repository.GetPriceHistory(productId, con, transaction);
            transaction.Commit();
            return history;
        }

        public void SetProductStatus(User currentUser, int productId, bool active)
        {
            using MySqlConnection con = DatabaseConnection.GetConnection();
            con.Open();
            using MySqlTransaction transaction = con.BeginTransaction(IsolationLevel.ReadCommitted);
            CheckAccess(currentUser, true, con, transaction);
            Product? product = repository.GetProduct(productId, true, true, con, transaction);
            if (product == null)
                throw new InvalidOperationException("Product not found. Refresh the list.");
            if (active && !product.IsActive)
            {
                List<ProductPurchaseUnit> units = repository.GetPurchaseUnits(productId, true, con, transaction);
                ValidateProductAndUnits(product, units, product, units, true, con, transaction);
            }
            repository.SetStatus(productId, active, con, transaction);
            transaction.Commit();
        }
    }
}
