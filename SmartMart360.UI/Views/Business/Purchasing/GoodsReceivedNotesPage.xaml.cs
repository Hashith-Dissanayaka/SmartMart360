using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SmartMart360.Core.Models;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using SmartMart360.Data.Services.Business.Purchasing;
using SmartMart360.UI.Views.Dialogs;

namespace SmartMart360.UI.Views.Business.Purchasing
{
    public partial class GoodsReceivedNotesPage : UserControl
    {
        private readonly User currentUser;
        private readonly GoodsReceivingService service = new();
        private List<GoodsReceivedNote> notes = new();
        private bool ready, busy;
        public GoodsReceivedNotesPage(User user)
        {
            currentUser = user;
            InitializeComponent();
            StatusFilter.ItemsSource = new[] { "All statuses", "Draft", "Completed", "Cancelled" };
            StatusFilter.SelectedIndex = 0;
            CloseOrderButton.Visibility = user.Role == "Manager" ? Visibility.Visible : Visibility.Collapsed;
            ready = true;
        }
        private async void Page_Loaded(object sender, RoutedEventArgs e) => await Reload();
        private async void Refresh_Click(object sender, RoutedEventArgs e) => await Reload();
        private async Task Reload()
        {
            if (busy) return;
            busy = true; PageRoot.IsEnabled = false; ResultText.Text = "Loading goods receipts...";
            try
            {
                int selected = (OrderPicker.SelectedItem as PurchaseOrder)?.PurchaseOrderId ?? 0;
                var data = await Task.Run(() => (service.GetNotes(currentUser), service.GetOpenOrders(currentUser)));
                notes = data.Item1; var open = data.Item2;
                OrderPicker.ItemsSource = open;
                OrderPicker.SelectedItem = open.FirstOrDefault(x => x.PurchaseOrderId == selected);
                TotalText.Text = notes.Count.ToString(); DraftText.Text = notes.Count(x => x.Status == "Draft").ToString();
                CompletedText.Text = notes.Count(x => x.Status == "Completed").ToString(); OpenOrdersText.Text = open.Count.ToString();
                ApplyFilter();
            }
            catch (Exception ex) { ResultText.Text = ex.Message; MessageBox.Show(ex.Message, "Goods received notes", MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { busy = false; PageRoot.IsEnabled = true; UpdateOrderButtons(); }
        }
        private void Filter_Changed(object sender, RoutedEventArgs e) { if (ready && !busy) ApplyFilter(); }
        private void ApplyFilter()
        {
            string search = SearchBox.Text.Trim(), status = StatusFilter.SelectedItem as string ?? "All statuses";
            var filtered = notes.Where(x => (status == "All statuses" || x.Status == status) && $"{x.GrnNumber} {x.PoNumber} {x.SupplierName} {x.DeliveryReference} {x.InvoiceNumber}".Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
            NotesTable.ItemsSource = filtered; EmptyText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ResultText.Text = $"Showing {filtered.Count} of {notes.Count} GRNs";
        }
        private void OrderPicker_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (ready) UpdateOrderButtons(); }
        private void UpdateOrderButtons()
        {
            var po = OrderPicker.SelectedItem as PurchaseOrder;
            NewButton.IsEnabled = !busy && po != null && GoodsReceivingRules.CanReceive(po.Status);
            CloseOrderButton.IsEnabled = !busy && currentUser.Role == "Manager" && po?.Status == PurchaseOrderStatus.PartiallyReceived;
        }
        private void Action_Loaded(object sender, RoutedEventArgs e) { if (sender is Button b) UpdateAction(b); }
        private void Action_Changed(object sender, DependencyPropertyChangedEventArgs e) { if (sender is Button b) UpdateAction(b); }
        private void UpdateAction(Button b) => b.IsEnabled = b.DataContext is GoodsReceivedNote n && GoodsReceivingRules.CanEdit(currentUser.Role, currentUser.UserId, n);
        private async void New_Click(object sender, RoutedEventArgs e)
        {
            if (OrderPicker.SelectedItem is not PurchaseOrder po) return;
            await Open(new GoodsReceivedNote { PurchaseOrderId = po.PurchaseOrderId, PoNumber = po.PoNumber, SupplierName = po.SupplierNameSnapshot, CreditDays = po.CreditDays, CreatedBy = currentUser.UserId, CreatorName = currentUser.FullName }, true);
        }
        private async void View_Click(object sender, RoutedEventArgs e) { if ((sender as Button)?.DataContext is GoodsReceivedNote n) await Open(n, false); }
        private async void Edit_Click(object sender, RoutedEventArgs e) { if ((sender as Button)?.DataContext is GoodsReceivedNote n) await Open(n, true); }
        private async Task Open(GoodsReceivedNote n, bool edit)
        {
            if (busy) return; busy = true; PageRoot.IsEnabled = false;
            try
            {
                var data = await Task.Run(() => { var note = n.GrnId == 0 ? n : service.GetNote(currentUser, n.GrnId); return (note, service.GetOrderLines(currentUser, note.PurchaseOrderId)); });
                var dialog = new GoodsReceivedNoteDialog(currentUser, data.Item1, data.Item2, edit) { Owner = Window.GetWindow(this) };
                dialog.ShowDialog();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Goods received notes", MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { busy = false; PageRoot.IsEnabled = true; }
            await Reload();
        }
        private string? AskReason(string title, string message)
        {
            // Reuse a simple modal; no additional window file or external dependency.
            var w = new Window { Title = title, Owner = Window.GetWindow(this), Width = 480, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false };
            w.SetResourceReference(Window.BackgroundProperty, "CardColor"); w.SetResourceReference(Window.ForegroundProperty, "TextColor");
            var panel = new StackPanel { Margin = new Thickness(18) }; w.Content = panel;
            panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            var text = new TextBox { MaxLength = 500, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 80 }; text.SetResourceReference(Control.BackgroundProperty, "InputColor"); text.SetResourceReference(Control.ForegroundProperty, "TextColor"); panel.Children.Add(text);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; panel.Children.Add(row);
            var back = new Button { Content = "Go back", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) }; back.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButtonStyle"); row.Children.Add(back);
            var ok = new Button { Content = "Confirm", IsEnabled = false }; ok.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButtonStyle"); row.Children.Add(ok);
            text.TextChanged += (_, _) => ok.IsEnabled = !string.IsNullOrWhiteSpace(text.Text); ok.Click += (_, _) => w.DialogResult = true;
            return w.ShowDialog() == true ? text.Text.Trim() : null;
        }
        private async void Cancel_Click(object sender, RoutedEventArgs e)
        {
            if (busy || (sender as Button)?.DataContext is not GoodsReceivedNote n) return;
            string? reason = AskReason("Cancel draft GRN", "Cancel this draft? No stock will be added. The record will remain visible."); if (reason == null) return;
            await RunAction(() => service.CancelDraft(currentUser, n, reason));
        }
        private async void CloseOrder_Click(object sender, RoutedEventArgs e)
        {
            if (busy || OrderPicker.SelectedItem is not PurchaseOrder po) return;
            string? reason = AskReason("Close remaining purchase order", "Close the unreceived balance? Already accepted stock remains unchanged."); if (reason == null) return;
            await RunAction(() => service.CloseRemainingOrder(currentUser, po.PurchaseOrderId, reason));
        }
        private async Task RunAction(Action action)
        {
            busy = true; PageRoot.IsEnabled = false;
            try { await Task.Run(action); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Goods received notes", MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { busy = false; PageRoot.IsEnabled = true; }
            await Reload();
        }
    }
}
