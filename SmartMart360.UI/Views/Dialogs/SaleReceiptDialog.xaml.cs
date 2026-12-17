using System;
using System.Text;
using System.Linq;
using SmartMart360.Core.Services.Business.Sales;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SmartMart360.Core.Models.Business.Sales;
namespace SmartMart360.UI.Views.Dialogs
{
    public partial class SaleReceiptDialog : Window
    {
        private readonly SaleReceipt receipt;
        public SaleReceiptDialog(SaleReceipt sale, bool newSale = false) { receipt = sale; InitializeComponent(); CashierReminder.Visibility = newSale ? Visibility.Visible : Visibility.Collapsed; CloseButton.Content = newSale ? "Next customer" : "Close"; ReceiptText.Text = BuildText(); ChangePanel.Visibility = receipt.Method == "Cash" ? Visibility.Visible : Visibility.Collapsed; SavedChange.Text = $"LKR {receipt.Change:N2}"; if (receipt.Method == "Cash") SavedPieces.Text = receipt.Change == 0 ? "Exact cash · no change" : string.Join(Environment.NewLine, PosRules.ChangeOptions(receipt.Change).Select((option, i) => $"Option {i + 1}: " + string.Join("  ·  ", option.Select(p => p.Denomination >= 1 ? $"Rs. {p.Denomination:N0} × {p.Count:N0}" : $"{p.Denomination * 100:0}¢ × {p.Count:N0}")))); }
        private string BuildText()
        {
            var s = new StringBuilder(); s.AppendLine("SMARTMART360"); s.AppendLine("SALES RECEIPT"); s.AppendLine(receipt.Number); s.AppendLine(receipt.Date.ToString("yyyy-MM-dd HH:mm:ss")); s.AppendLine("Cashier: " + receipt.Cashier); s.AppendLine(new string('-', 38));
            foreach (var line in receipt.Lines) { s.AppendLine(line.Name); s.AppendLine($"  {line.Quantity:0.###} {line.Unit} x {line.Price:N2}"); s.AppendLine($"  LKR {line.Total:N2}"); }
            s.AppendLine(new string('-', 38)); s.AppendLine($"Subtotal   LKR {receipt.Subtotal:N2}"); s.AppendLine($"Discount   LKR {receipt.Discount:N2}"); s.AppendLine($"TOTAL      LKR {receipt.Total:N2}"); s.AppendLine($"Payment    {receipt.Method}"); s.AppendLine($"Received   LKR {receipt.Paid:N2}"); s.AppendLine($"Change     LKR {receipt.Change:N2}"); if (receipt.Method == "Card") s.AppendLine("Terminal ref: " + receipt.Reference); s.AppendLine(new string('-', 38)); s.AppendLine("Thank you for shopping with us."); return s.ToString();
        }
        private void Print_Click(object sender, RoutedEventArgs e)
        {
            try { var dialog = new PrintDialog(); if (dialog.ShowDialog() != true) return; double width = Math.Max(80, dialog.PrintableAreaWidth), height = Math.Max(80, dialog.PrintableAreaHeight); var doc = new FlowDocument(new Paragraph(new Run(BuildText()))) { FontFamily = new FontFamily("Consolas"), FontSize = 11, Foreground = Brushes.Black, PagePadding = new Thickness(8), PageWidth = width, PageHeight = height, ColumnWidth = Math.Max(64, width - 16) }; dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, "SmartMart360 " + receipt.Number); }
            catch (Exception ex) { MessageBox.Show(this, "Sale remains saved. Printing failed: " + ex.Message, "Print receipt", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
