using System;
using System.Collections.Generic;
using System.Linq;
namespace SmartMart360.Core.Services.Business.Sales
{
    public static class PosRules
    {
        public const decimal MoneyLimit = 9999999999999999.99m;
        // Stable order: never reorder without migrating stored count arrays.
        public static decimal[] CashCountDenominations() => new decimal[] { 5000, 2000, 1000, 500, 200, 100, 50, 20, 10, 5, 2, 1, 0.50m, 0.25m, 0.10m, 0.05m, 0.02m, 0.01m };
        public static decimal CashCountTotal(IReadOnlyList<int> counts)
        {
            var ds = CashCountDenominations();
            if (counts == null || counts.Count != ds.Length) throw new ArgumentException("Invalid denomination count.");
            decimal total = 0;
            for (int i = 0; i < ds.Length; i++) { if (counts[i] < 0 || counts[i] > 1000000) throw new ArgumentException("Enter whole nonnegative cash piece counts (max 1,000,000)."); total += ds[i] * counts[i]; }
            if (!ValidMoney(total)) throw new ArgumentException("Cash total exceeds limit.");
            return total;
        }
        public static bool CanAutoCloseShift(decimal expected, decimal counted)
        {
            if (!ValidMoney(expected) || !ValidMoney(counted)) throw new ArgumentException("Invalid cash reconciliation amount.");
            return expected == counted;
        }
        public static bool CanApproveShift(string role, int reviewer, int submittedBy) => role == "Manager" && reviewer != submittedBy;
        public static bool CanAccess(string role) => role == "Cashier" || role == "Manager";
        public static bool CanDiscount(string role) => role == "Manager";
        public static bool ValidQuantity(decimal q, bool fractional) => q > 0 && q <= 999999999999999.999m && decimal.Round(q, 3) == q && (fractional || decimal.Truncate(q) == q);
        public static bool ValidMoney(decimal value) => value >= 0 && value <= MoneyLimit && decimal.Round(value, 2) == value;
        public static decimal LineTotal(decimal quantity, decimal price, bool fractional)
        {
            if (!ValidQuantity(quantity, fractional) || !ValidMoney(price) || price <= 0) throw new ArgumentException("Invalid quantity or selling price.");
            decimal total = decimal.Round(quantity * price, 2, MidpointRounding.AwayFromZero);
            if (total <= 0 || !ValidMoney(total)) throw new ArgumentException("Line total is outside the permitted range.");
            return total;
        }
        public static decimal Net(decimal subtotal, decimal discount, string role)
        {
            if (!ValidMoney(subtotal) || subtotal <= 0 || !ValidMoney(discount) || discount >= subtotal) throw new ArgumentException("Discount must be nonnegative and below subtotal.");
            if (discount > 0 && !CanDiscount(role)) throw new ArgumentException("Only a Manager may apply a discount.");
            return subtotal - discount;
        }
        public static decimal Change(decimal total, string method, decimal paid, string reference)
        {
            if (!ValidMoney(total) || total <= 0 || !ValidMoney(paid) || paid < total) throw new ArgumentException("Payment must cover the bill.");
            if (method == "Cash") return paid - total;
            if (method == "Card" && paid == total && !string.IsNullOrWhiteSpace(reference) && reference.Trim().Length <= 100) return 0;
            throw new ArgumentException("Card payment must match total and have a terminal reference. No card numbers.");
        }
        // Suggested cash denominations, not a live cash-drawer inventory.
        public static List<(decimal Denomination, decimal Count)> ChangePieces(decimal change)
        {
            if (!ValidMoney(change)) throw new ArgumentException("Invalid change amount.");
            var result = new List<(decimal Denomination, decimal Count)>();
            foreach (decimal d in new decimal[] { 5000, 2000, 1000, 500, 100, 50, 20, 10, 5, 2, 1, 0.50m, 0.25m, 0.10m, 0.05m, 0.02m, 0.01m })
            {
                decimal count = decimal.Floor(change / d);
                if (count > 0) { result.Add((d, count)); change -= count * d; }
            }
            return result;
        }
        // Alternative exact combinations. Split one note/coin at a time; never suggest Rs.200.
        // At most three distinct options; some small amounts have fewer possibilities.
        public static List<List<(decimal Denomination, decimal Count)>> ChangeOptions(decimal change)
        {
            var first = ChangePieces(change);
            var result = new List<List<(decimal Denomination, decimal Count)>>();
            if (first.Count == 0) return result;
            result.Add(first);
            var seen = new HashSet<string>();
            string Key(List<(decimal Denomination, decimal Count)> p) => string.Join(";", p.Select(x => x.Denomination.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + x.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            seen.Add(Key(first));
            decimal[] denominations = { 5000, 2000, 1000, 500, 100, 50, 20, 10, 5, 2, 1, 0.50m, 0.25m, 0.10m, 0.05m, 0.02m, 0.01m };
            for (int i = 0; i < result.Count && result.Count < 3; i++)
            {
                var candidates = new List<List<(decimal Denomination, decimal Count)>>();
                foreach (var piece in result[i])
                {
                    // Do not split whole-rupee change into cent coins just to manufacture extra choices.
                    decimal remainder = piece.Denomination;
                    var map = result[i].ToDictionary(p => p.Denomination, p => p.Count);
                    map[piece.Denomination]--;
                    foreach (decimal d in denominations.Where(d => d < piece.Denomination && (piece.Denomination < 1 || d >= 1)))
                    {
                        decimal count = decimal.Floor(remainder / d);
                        if (count == 0) continue;
                        map[d] = map.TryGetValue(d, out decimal old) ? old + count : count;
                        remainder -= count * d;
                    }
                    if (remainder != 0) continue;
                    var option = map.Where(p => p.Value > 0).OrderByDescending(p => p.Key).Select(p => (Denomination: p.Key, Count: p.Value)).ToList();
                    if (seen.Add(Key(option))) candidates.Add(option);
                }
                foreach (var option in candidates.OrderBy(p => p.Sum(x => x.Count)).ThenBy(p => p.Count))
                {
                    result.Add(option); if (result.Count == 3) break;
                }
            }
            return result;
        }
        public static decimal PercentageDiscount(decimal subtotal, decimal percent)
        {
            if (!ValidMoney(subtotal) || subtotal <= 0 || percent < 0 || percent >= 100 || decimal.Round(percent, 2) != percent) throw new ArgumentException("Enter a percentage from 0 to less than 100, with at most two decimals.");
            return decimal.Round(subtotal * percent / 100, 2, MidpointRounding.AwayFromZero);
        }
        public static decimal RefundPortion(decimal lineTotal, decimal sold, decimal prior, decimal quantity)
        {
            if (sold <= 0 || lineTotal <= 0 || prior < 0 || quantity <= 0 || prior + quantity > sold || decimal.Round(quantity, 3) != quantity) throw new ArgumentException("Return quantity exceeds the remaining sold quantity.");
            return decimal.Round(lineTotal * ((prior + quantity) / sold), 2, MidpointRounding.AwayFromZero) - decimal.Round(lineTotal * (prior / sold), 2, MidpointRounding.AwayFromZero);
        }
        public static decimal RefundNet(decimal subtotal, decimal net, decimal priorGross, decimal nextGross, decimal priorRefund)
        {
            if (subtotal <= 0 || net <= 0 || net > subtotal || priorGross < 0 || nextGross < 0 || priorGross + nextGross > subtotal || priorRefund < 0) throw new ArgumentException("Invalid refund totals.");
            decimal target = decimal.Round(net * ((priorGross + nextGross) / subtotal), 2, MidpointRounding.AwayFromZero);
            if (target < priorRefund || target > net) throw new ArgumentException("Refund totals inconsistent.");
            return target - priorRefund;
        }
    }
}
