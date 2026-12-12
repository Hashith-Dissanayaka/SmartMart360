using System;
using System.Collections.Generic;
using MySqlConnector;
using SmartMart360.Core.Models.Business.Products;

namespace SmartMart360.Data.Repositories.Business.Products
{
    // SQL operations are internal; the UI must use ProductService.
    public class ProductRepository
    {
        private Product ReadProduct(MySqlDataReader reader)
        {
            Product product = new Product();
            FillProduct(product, reader);
            return product;
        }

        private void FillProduct(Product product, MySqlDataReader reader)
        {
            product.ProductId = reader.GetInt32("product_id");
            product.ProductName = reader.GetString("product_name");
            product.Barcode = reader.GetString("barcode");
            product.CategoryId = reader.GetInt32("category_id");
            if (!reader.IsDBNull(reader.GetOrdinal("brand_id")))
                product.BrandId = reader.GetInt32("brand_id");
            product.BaseUnitId = reader.GetInt32("base_unit_id");
            if (!reader.IsDBNull(reader.GetOrdinal("description")))
                product.Description = reader.GetString("description");
            product.ReferenceUnitCost = reader.GetDecimal("reference_unit_cost");
            product.SellingPrice = reader.GetDecimal("selling_price");
            product.MinimumStockLevel = reader.GetDecimal("minimum_stock_level");
            product.TracksExpiry = reader.GetBoolean("tracks_expiry");
            product.IsActive = reader.GetBoolean("is_active");
            product.CreatedAt = reader.GetDateTime("created_at");
            product.UpdatedAt = reader.GetDateTime("updated_at");
        }

        internal List<ProductListItem> GetProducts(bool showCosts,
            MySqlConnection con, MySqlTransaction transaction)
        {
            List<ProductListItem> products = new List<ProductListItem>();
            string query = @"SELECT p.product_id, p.product_name, p.barcode, p.category_id,
                p.brand_id, p.base_unit_id, p.description,
                CASE WHEN @showCosts THEN p.reference_unit_cost ELSE 0 END AS reference_unit_cost,
                p.selling_price, p.minimum_stock_level, p.tracks_expiry, p.is_active,
                p.created_at, p.updated_at, c.category_name,
                COALESCE(b.brand_name, '') AS brand_name, u.unit_name, u.unit_symbol,
                u.allows_decimal, (p.product_image IS NOT NULL) AS has_image
                FROM products p JOIN categories c ON p.category_id = c.category_id
                LEFT JOIN brands b ON p.brand_id = b.brand_id
                JOIN units u ON p.base_unit_id = u.unit_id
                ORDER BY p.product_name, p.product_id";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@showCosts", showCosts);
            using MySqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                ProductListItem item = new ProductListItem();
                FillProduct(item, reader);
                item.CategoryName = reader.GetString("category_name");
                item.BrandName = reader.GetString("brand_name");
                item.UnitName = reader.GetString("unit_name");
                item.UnitSymbol = reader.GetString("unit_symbol");
                item.AllowsDecimal = reader.GetBoolean("allows_decimal");
                item.HasImage = reader.GetBoolean("has_image");
                products.Add(item);
            }
            return products;
        }

        // Load only the images on the current grid page, never the entire catalog.
        internal Dictionary<int, byte[]> GetProductImages(List<int> productIds,
            MySqlConnection con, MySqlTransaction transaction)
        {
            Dictionary<int, byte[]> images = new Dictionary<int, byte[]>();
            if (productIds.Count == 0) return images;
            List<string> parameters = new List<string>();
            for (int i = 0; i < productIds.Count; i++)
                parameters.Add("@id" + i);
            string query = "SELECT product_id, product_image FROM products WHERE product_id IN (" +
                string.Join(",", parameters) + ") AND product_image IS NOT NULL " +
                "AND OCTET_LENGTH(product_image) <= 2097152";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            for (int i = 0; i < productIds.Count; i++)
                cmd.Parameters.AddWithValue(parameters[i], productIds[i]);
            using MySqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
                images.Add(reader.GetInt32("product_id"), (byte[])reader["product_image"]);
            return images;
        }

        internal Product? GetProduct(int productId, bool showCosts, bool lockRow,
            MySqlConnection con, MySqlTransaction transaction)
        {
            string query = @"SELECT product_id, product_name, barcode, category_id, brand_id,
                base_unit_id, description, product_image,
                CASE WHEN @showCosts THEN reference_unit_cost ELSE 0 END AS reference_unit_cost,
                selling_price, minimum_stock_level, tracks_expiry, is_active, created_at, updated_at
                FROM products WHERE product_id = @id";
            if (lockRow)
                query += " FOR UPDATE";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", productId);
            cmd.Parameters.AddWithValue("@showCosts", showCosts);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (!reader.Read())
                return null;
            Product product = ReadProduct(reader);
            if (!reader.IsDBNull(reader.GetOrdinal("product_image")))
                product.ProductImage = (byte[])reader["product_image"];
            return product;
        }

        internal List<ProductPurchaseUnit> GetPurchaseUnits(int productId, bool lockRows,
            MySqlConnection con, MySqlTransaction transaction)
        {
            List<ProductPurchaseUnit> units = new List<ProductPurchaseUnit>();
            string query = @"SELECT purchase_unit_id, product_id, unit_id, base_quantity,
                reference_purchase_cost, is_active, created_at, updated_at
                FROM product_purchase_units WHERE product_id = @id ORDER BY purchase_unit_id";
            if (lockRows)
                query += " FOR UPDATE";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", productId);
            using MySqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                ProductPurchaseUnit unit = new ProductPurchaseUnit();
                unit.PurchaseUnitId = reader.GetInt32("purchase_unit_id");
                unit.ProductId = reader.GetInt32("product_id");
                unit.UnitId = reader.GetInt32("unit_id");
                unit.BaseQuantity = reader.GetDecimal("base_quantity");
                unit.ReferencePurchaseCost = reader.GetDecimal("reference_purchase_cost");
                unit.IsActive = reader.GetBoolean("is_active");
                unit.CreatedAt = reader.GetDateTime("created_at");
                unit.UpdatedAt = reader.GetDateTime("updated_at");
                units.Add(unit);
            }
            return units;
        }

        // Only fixed SQL statements are selected here; no user-provided table names.
        private string LookupQuery(string kind)
        {
            switch (kind)
            {
                case "Category":
                    return "SELECT category_id AS id, category_name AS name, '' AS symbol, 0 AS allows_decimal, is_active FROM categories";
                case "Brand":
                    return "SELECT brand_id AS id, brand_name AS name, '' AS symbol, 0 AS allows_decimal, is_active FROM brands";
                case "Unit":
                    return "SELECT unit_id AS id, unit_name AS name, unit_symbol AS symbol, allows_decimal, is_active FROM units";
                default:
                    throw new ArgumentException("Invalid lookup type.");
            }
        }

        private ProductLookup ReadLookup(MySqlDataReader reader)
        {
            ProductLookup item = new ProductLookup();
            item.Id = reader.GetInt32("id");
            item.Name = reader.GetString("name");
            item.Symbol = reader.GetString("symbol");
            item.AllowsDecimal = reader.GetBoolean("allows_decimal");
            item.IsActive = reader.GetBoolean("is_active");
            return item;
        }

        internal List<ProductLookup> GetLookups(string kind, bool activeOnly,
            MySqlConnection con, MySqlTransaction transaction)
        {
            List<ProductLookup> items = new List<ProductLookup>();
            string query = LookupQuery(kind);
            if (activeOnly)
                query += " WHERE is_active = TRUE";
            query += " ORDER BY name";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            using MySqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
                items.Add(ReadLookup(reader));
            return items;
        }

        internal ProductLookup? GetLookupForUpdate(string kind, int id,
            MySqlConnection con, MySqlTransaction transaction)
        {
            string query = LookupQuery(kind);
            switch (kind)
            {
                case "Category": query += " WHERE category_id = @id"; break;
                case "Brand": query += " WHERE brand_id = @id"; break;
                case "Unit": query += " WHERE unit_id = @id"; break;
            }
            query += " FOR UPDATE";
            using MySqlCommand cmd = new MySqlCommand(query, con, transaction);
            cmd.Parameters.AddWithValue("@id", id);
            using MySqlDataReader reader = cmd.ExecuteReader();
            if (reader.Read())
                return ReadLookup(reader);
            return null;
        }

        internal bool BarcodeExists(string barcode, int excludedId,
            MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(@"SELECT COUNT(*) FROM products
                WHERE barcode = @barcode AND product_id <> @id", con, transaction);
            cmd.Parameters.AddWithValue("@barcode", barcode);
            cmd.Parameters.AddWithValue("@id", excludedId);
            return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
        }

        // Advisory match only: include inactive products and treat two NULL brands as equal.
        internal bool NameAndBrandExists(string name, int? brandId, int excludedId,
            MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(@"SELECT EXISTS (
                SELECT 1 FROM products
                WHERE product_name = @name AND brand_id <=> @brand
                    AND product_id <> @id)", con, transaction);
            cmd.Parameters.AddWithValue("@name", name);
            cmd.Parameters.AddWithValue("@brand", (object?)brandId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@id", excludedId);
            return Convert.ToInt64(cmd.ExecuteScalar()) != 0;
        }

        private void AddProductParameters(MySqlCommand cmd, Product product)
        {
            cmd.Parameters.AddWithValue("@name", product.ProductName.Trim());
            cmd.Parameters.AddWithValue("@barcode", product.Barcode.Trim());
            cmd.Parameters.AddWithValue("@category", product.CategoryId);
            cmd.Parameters.AddWithValue("@brand", (object?)product.BrandId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@baseUnit", product.BaseUnitId);
            cmd.Parameters.AddWithValue("@description", (object?)product.Description?.Trim() ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@image", (object?)product.ProductImage ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@cost", product.ReferenceUnitCost);
            cmd.Parameters.AddWithValue("@price", product.SellingPrice);
            cmd.Parameters.AddWithValue("@minimum", product.MinimumStockLevel);
            cmd.Parameters.AddWithValue("@expiry", product.TracksExpiry);
        }

        internal int AddProduct(Product product, MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(@"INSERT INTO products
                (product_name, barcode, category_id, brand_id, base_unit_id, description,
                 product_image, reference_unit_cost, selling_price, minimum_stock_level, tracks_expiry, is_active)
                VALUES (@name, @barcode, @category, @brand, @baseUnit, @description,
                        @image, @cost, @price, @minimum, @expiry, TRUE)", con, transaction);
            AddProductParameters(cmd, product);
            cmd.ExecuteNonQuery();
            return checked((int)cmd.LastInsertedId);
        }

        internal void UpdateProduct(Product product, MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(@"UPDATE products SET product_name = @name,
                barcode = @barcode, category_id = @category, brand_id = @brand, base_unit_id = @baseUnit,
                description = @description, product_image = @image, reference_unit_cost = @cost,
                selling_price = @price, minimum_stock_level = @minimum, tracks_expiry = @expiry
                WHERE product_id = @id", con, transaction);
            AddProductParameters(cmd, product);
            cmd.Parameters.AddWithValue("@id", product.ProductId);
            cmd.ExecuteNonQuery();
        }

        internal void UpdatePrices(int productId, decimal cost, decimal price,
            MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(@"UPDATE products
                SET reference_unit_cost = @cost, selling_price = @price
                WHERE product_id = @id", con, transaction);
            cmd.Parameters.AddWithValue("@cost", cost);
            cmd.Parameters.AddWithValue("@price", price);
            cmd.Parameters.AddWithValue("@id", productId);
            cmd.ExecuteNonQuery();
        }

        internal void AddPriceHistory(Product original, decimal newCost, decimal newPrice,
            int userId, string reason, MySqlConnection con, MySqlTransaction transaction)
        {
            // The user row is locked by the service before this transaction writes.
            using MySqlCommand cmd = new MySqlCommand(@"INSERT INTO product_price_history
                (product_id, old_reference_cost, new_reference_cost, old_selling_price,
                 new_selling_price, changed_by_user_id, changed_by_username, reason)
                SELECT @product, @oldCost, @newCost, @oldPrice, @newPrice,
                       user_id, username, @reason FROM users WHERE user_id = @user", con, transaction);
            cmd.Parameters.AddWithValue("@product", original.ProductId);
            cmd.Parameters.AddWithValue("@oldCost", original.ReferenceUnitCost);
            cmd.Parameters.AddWithValue("@newCost", newCost);
            cmd.Parameters.AddWithValue("@oldPrice", original.SellingPrice);
            cmd.Parameters.AddWithValue("@newPrice", newPrice);
            cmd.Parameters.AddWithValue("@user", userId);
            cmd.Parameters.AddWithValue("@reason", reason.Trim());
            if (cmd.ExecuteNonQuery() != 1)
                throw new InvalidOperationException("Unable to record price history.");
        }

        internal List<ProductPriceHistory> GetPriceHistory(int productId,
            MySqlConnection con, MySqlTransaction transaction)
        {
            List<ProductPriceHistory> history = new List<ProductPriceHistory>();
            using MySqlCommand cmd = new MySqlCommand(@"SELECT history_id, old_reference_cost,
                new_reference_cost, old_selling_price, new_selling_price, changed_by_username,
                reason, changed_at FROM product_price_history WHERE product_id = @id
                ORDER BY history_id DESC", con, transaction);
            cmd.Parameters.AddWithValue("@id", productId);
            using MySqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                history.Add(new ProductPriceHistory
                {
                    HistoryId = reader.GetInt64("history_id"),
                    OldReferenceCost = reader.GetDecimal("old_reference_cost"),
                    NewReferenceCost = reader.GetDecimal("new_reference_cost"),
                    OldSellingPrice = reader.GetDecimal("old_selling_price"),
                    NewSellingPrice = reader.GetDecimal("new_selling_price"),
                    ChangedBy = reader.GetString("changed_by_username"),
                    Reason = reader.GetString("reason"),
                    ChangedAt = reader.GetDateTime("changed_at")
                });
            }
            return history;
        }

        internal void AddPurchaseUnit(int productId, ProductPurchaseUnit unit,
            MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(@"INSERT INTO product_purchase_units
                (product_id, unit_id, base_quantity, reference_purchase_cost, is_active)
                VALUES (@product, @unit, @quantity, @cost, @active)", con, transaction);
            cmd.Parameters.AddWithValue("@product", productId);
            cmd.Parameters.AddWithValue("@unit", unit.UnitId);
            cmd.Parameters.AddWithValue("@quantity", unit.BaseQuantity);
            cmd.Parameters.AddWithValue("@cost", unit.ReferencePurchaseCost);
            cmd.Parameters.AddWithValue("@active", unit.IsActive);
            cmd.ExecuteNonQuery();
        }

        internal void UpdatePurchaseUnit(int productId, ProductPurchaseUnit unit,
            MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(@"UPDATE product_purchase_units
                SET reference_purchase_cost = @cost, is_active = @active
                WHERE purchase_unit_id = @id AND product_id = @product", con, transaction);
            cmd.Parameters.AddWithValue("@id", unit.PurchaseUnitId);
            cmd.Parameters.AddWithValue("@product", productId);
            cmd.Parameters.AddWithValue("@cost", unit.ReferencePurchaseCost);
            cmd.Parameters.AddWithValue("@active", unit.IsActive);
            cmd.ExecuteNonQuery();
        }

        internal void SetStatus(int productId, bool active,
            MySqlConnection con, MySqlTransaction transaction)
        {
            using MySqlCommand cmd = new MySqlCommand(
                "UPDATE products SET is_active = @active WHERE product_id = @id", con, transaction);
            cmd.Parameters.AddWithValue("@id", productId);
            cmd.Parameters.AddWithValue("@active", active);
            cmd.ExecuteNonQuery();
        }
    }
}
