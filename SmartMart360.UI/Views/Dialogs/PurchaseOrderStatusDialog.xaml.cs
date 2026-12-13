using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;

namespace SmartMart360.UI.Views.Dialogs
{
    public partial class PurchaseOrderStatusDialog : Window
    {
        private readonly bool requiresReason;
        private bool ready;
        private readonly PurchaseOrder reviewedOrder;
        private readonly bool approvalAction;
        public bool AcceptedVariances { get; private set; }
        public string Reason { get; private set; } = "";

        public PurchaseOrderStatusDialog(PurchaseOrder order, string action)
        {
            reviewedOrder = order;
            approvalAction = action == "Confirm" || action == "Approve";
            requiresReason = action == "Cancel" || action == "Return" || action == "Reject";
            InitializeComponent();
            Subtitle.Text = order.PoNumber + "  •  " + PurchaseOrderStatusText.ToDatabaseValue(order.Status);
            SummaryText.Text = "Supplier: " + order.SupplierNameSnapshot
                + "\nExpected delivery: " + (order.ExpectedDeliveryDate.HasValue ? order.ExpectedDeliveryDate.Value.ToString("yyyy-MM-dd") : "Not specified")
                + "\nCredit days: " + order.CreditDays + "  •  " + order.Items.Count + " item(s)";
            if (action == "Approve" || action == "Return" || action == "Reject")
            {
                SummaryText.Text += "\nCreated by user ID: " + order.CreatedBy
                    + "\nNotes: " + (string.IsNullOrWhiteSpace(order.Notes) ? "None" : order.Notes);
            }
            TotalText.Text = "Order total: Rs. " + order.OrderTotal.ToString("N2");
            ItemsTable.ItemsSource = order.Items;
            VarianceText.Text = "Default credit days: " + (order.DefaultCreditDaysSnapshot?.ToString() ?? "Not recorded (legacy order)");
            if (PurchaseOrderVarianceRules.NeedsCreditReview(order))
                VarianceText.Text += "\nRequested credit days: " + order.CreditDays + " | Reason: " + (order.CreditTermsChangeReason ?? "Not recorded");
            foreach (PurchaseOrderItem item in order.Items)
            {
                if (!PurchaseOrderVarianceRules.NeedsPriceReview(item)) continue;
                decimal diff = item.OrderPurchaseCost - item.ReferencePurchaseCost;
                VarianceText.Text += "\n\n" + item.ProductNameSnapshot + " / " + item.PurchaseUnitSnapshot
                    + "\nReference: Rs. " + item.ReferencePurchaseCost.ToString("N2") + " | Quote: Rs. " + item.OrderPurchaseCost.ToString("N2")
                    + "\nDifference per package: Rs. " + diff.ToString("+0.00;-0.00;0.00")
                    + (item.ReferencePurchaseCost == 0 ? " (No reference price)" : " (" + (diff / item.ReferencePurchaseCost * 100m).ToString("+0.00;-0.00;0.00") + "%)")
                    + "\nReason: " + (item.PriceChangeReason ?? "Not recorded");
            }
            AcceptVarianceBox.Visibility = approvalAction && PurchaseOrderVarianceRules.NeedsReview(order) ? Visibility.Visible : Visibility.Collapsed;
            if (action == "Cancel")
            {
                Heading.Text = "Cancel purchase order?";
                WarningText.Text = "This order will be permanently marked Cancelled. Its order number and history will be retained. No stock or supplier payment is changed.";
                ReasonLabel.Text = "Cancellation reason *";
                ApplyButton.Content = "Cancel order";
                ApplyButton.Style = (Style)FindResource("SecondaryButtonStyle");
                ApplyButton.SetResourceReference(Control.ForegroundProperty, "DangerColor");
            }
            else if (action == "Submit")
            {
                Heading.Text = "Submit for approval?";
                WarningText.Text = "Submitting locks the order for Manager review. It is not approved or sent to the supplier yet. Stock and supplier debt are unchanged.";
                ApplyButton.Content = "Submit for approval";
            }
            else if (action == "Confirm")
            {
                Heading.Text = "Confirm purchase order?";
                WarningText.Text = "Confirming changes Draft to Ordered. The order can no longer be edited. Stock and supplier debt are not created by this action.";
                ApplyButton.Content = "Confirm order";
            }
            else if (action == "Approve")
            {
                Heading.Text = "Approve purchase order?";
                WarningText.Text = "Approval changes Pending Approval to Ordered. The order can no longer be edited. Stock and supplier debt are unchanged. No order is automatically sent to the supplier.";
                ApplyButton.Content = "Approve order";
            }
            else if (action == "Return")
            {
                Heading.Text = "Return for correction?";
                WarningText.Text = "The order will be marked Returned. Its creator can correct it and submit it again. Your reason will be saved in the order history.";
                ReasonLabel.Text = "Return reason *";
                ApplyButton.Content = "Return order";
                ApplyButton.Style = (Style)FindResource("SecondaryButtonStyle");
                ApplyButton.SetResourceReference(Control.ForegroundProperty, "WarningColor");
            }
            else if (action == "Reject")
            {
                Heading.Text = "Reject purchase order?";
                WarningText.Text = "The order will be marked Rejected. It cannot be edited or resubmitted. Your reason will be saved in the order history.";
                ReasonLabel.Text = "Rejection reason *";
                ApplyButton.Content = "Reject order";
                ApplyButton.Style = (Style)FindResource("SecondaryButtonStyle");
                ApplyButton.SetResourceReference(Control.ForegroundProperty, "DangerColor");
            }
            else throw new ArgumentException("Unknown purchase order action.", nameof(action));
            ReasonPanel.Visibility = requiresReason ? Visibility.Visible : Visibility.Collapsed;
            ready = true;
            ValidateReason();
        }

        private bool ValidateReason()
        {
            if (!requiresReason)
            {
                string varianceError = "";
                if (approvalAction) varianceError = PurchaseOrderVarianceRules.ValidateApproval(reviewedOrder, AcceptVarianceBox.IsChecked == true);
                else if (ApplyButton.Content?.ToString() == "Submit for approval") varianceError = PurchaseOrderVarianceRules.Validate(reviewedOrder);
                VarianceError.Text = varianceError;
                ApplyButton.IsEnabled = varianceError == "";
                return varianceError == "";
            }
            string error = PurchaseOrderValidationService.ValidateReason(ReasonBox.Text);
            ReasonError.Text = error;
            ReasonError.Visibility = error == "" ? Visibility.Collapsed : Visibility.Visible;
            ApplyButton.IsEnabled = error == "";
            return error == "";
        }
        private void Acceptance_Changed(object sender, RoutedEventArgs e)
        { if (ready) ValidateReason(); }
        private void Reason_Changed(object sender, TextChangedEventArgs e)
        {
            if (ready) ValidateReason();
        }
        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateReason()) return;
            Reason = requiresReason ? ReasonBox.Text.Trim() : "";
            AcceptedVariances = approvalAction && AcceptVarianceBox.IsChecked == true;
            // This dialog only approves the action. The data service performs the transaction.
            DialogResult = true;
        }
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (Owner != null)
            {
                Height = Math.Min(Height, Math.Max(360, Owner.ActualHeight - 40));
                Width = Math.Min(Width, Math.Max(420, Owner.ActualWidth - 40));
            }
            if (SystemParameters.ClientAreaAnimation)
            {
                TimeSpan duration = TimeSpan.FromMilliseconds(220);
                DialogCard.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration));
                DialogScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, duration));
                DialogScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, duration));
            }
            if (requiresReason) ReasonBox.Focus();
        }
    }
}
