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
            Subtitle.Text = (order.PurchaseOrderId == 0 ? "PO number assigned on confirmation" : order.PoNumber)
                + "  •  " + PurchaseOrderStatusText.ToDatabaseValue(order.Status);
            SummaryText.Text = "Supplier: " + order.SupplierNameSnapshot
                + "\nExpected delivery: " + (order.ExpectedDeliveryDate.HasValue ? order.ExpectedDeliveryDate.Value.ToString("yyyy-MM-dd") : "Not specified")
                + "\nCredit days: " + order.CreditDays + "  •  " + order.Items.Count + " item(s)";
            if (action == "Confirm" || action == "Approve" || action == "Return" || action == "Reject")
            {
                SummaryText.Text += "\nCreated by user ID: " + order.CreatedBy
                    + "\nNotes: " + (string.IsNullOrWhiteSpace(order.Notes) ? "None" : order.Notes);
            }
            TotalText.Text = "Order total: Rs. " + order.OrderTotal.ToString("N2");
            ItemsTable.ItemsSource = order.Items;
            if (approvalAction || action == "Return" || action == "Reject")
                ShowFinancialReview(order);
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
                WarningText.Text = (order.PurchaseOrderId == 0
                    ? "Confirming saves this new order directly as Ordered. Going back does not save it. "
                    : "Confirming changes Draft to Ordered. ")
                    + "This is direct Manager confirmation, not independent approval. The order can no longer be edited. Stock and supplier debt are unchanged.";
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

        // Display-only comparison using saved order quantities and reference snapshots.
        // Do not change order amounts or approval validation here.
        private void ShowFinancialReview(PurchaseOrder order)
        {
            FinancialReviewPanel.Visibility = Visibility.Visible;
            FinancialActualText.Text = "Rs. " + order.OrderTotal.ToString("N2");
            decimal referenceTotal = 0m;
            decimal comparableActual = 0m;
            decimal increases = 0m;
            decimal savings = 0m;
            decimal unknownReferenceTotal = 0m;
            int unknownReferenceCount = 0;
            int comparableCount = 0;

            try
            {
                foreach (PurchaseOrderItem item in order.Items)
                {
                    // Zero is not a known reference price; never treat the entire quote as an increase.
                    if (item.ReferencePurchaseCost <= 0m)
                    {
                        unknownReferenceCount++;
                        unknownReferenceTotal += item.LineTotal;
                        continue;
                    }
                    // Same per-line monetary rounding as PurchaseOrderCalculationService.
                    decimal referenceLine = decimal.Round(item.OrderedQuantity * item.ReferencePurchaseCost,
                        2, MidpointRounding.AwayFromZero);
                    decimal difference = item.LineTotal - referenceLine;
                    referenceTotal += referenceLine;
                    comparableActual += item.LineTotal;
                    comparableCount++;
                    if (difference > 0m) increases += difference;
                    else if (difference < 0m) savings += -difference;
                }

                if (comparableCount == 0)
                {
                    FinancialReferenceText.Text = "Not available";
                    FinancialIncreasesText.Text = "Not available";
                    FinancialSavingsText.Text = "Not available";
                    FinancialNetText.Text = "Not available";
                }
                else
                {
                    string scope = unknownReferenceCount > 0 ? " (known references only)" : "";
                    FinancialReferenceText.Text = "Rs. " + referenceTotal.ToString("N2");
                    FinancialIncreasesText.Text = "Rs. " + increases.ToString("N2");
                    if (increases > 0m) FinancialIncreasesText.SetResourceReference(TextBlock.ForegroundProperty, "DangerColor");
                    FinancialSavingsText.Text = "Rs. " + savings.ToString("N2");
                    FinancialSavingsText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessColor");
                    decimal net = increases - savings;
                    string netLabel = net > 0m ? "Net additional expenditure" : net < 0m ? "Net savings" : "Net price difference";
                    FinancialNetLabel.Text = netLabel + scope;
                    FinancialNetText.Text = "Rs. " + Math.Abs(net).ToString("N2");
                    if (referenceTotal > 0m)
                    {
                        FinancialPercentText.Text = (net / referenceTotal * 100m).ToString("+0.00;-0.00;0.00") + "%";
                        FinancialPercentText.Visibility = Visibility.Visible;
                    }
                    string netColor = net > 0m ? "DangerColor" : net < 0m ? "SuccessColor" : "TextColor";
                    FinancialNetText.SetResourceReference(TextBlock.ForegroundProperty, netColor);
                    FinancialPercentText.SetResourceReference(TextBlock.ForegroundProperty, netColor);
                }

                if (unknownReferenceCount > 0)
                {
                    FinancialNoteText.Visibility = Visibility.Visible;
                    FinancialNoteText.Text = "Reference and variance cards include known reference prices only. " + unknownReferenceCount + " item(s) have no reference price. Their quoted total is Rs. "
                        + unknownReferenceTotal.ToString("N2") + ". A full-order price variance cannot be calculated.";
                    if (comparableCount > 0)
                        FinancialNoteText.Text += " Quoted total for comparable items: Rs. " + comparableActual.ToString("N2") + ".";
                }
                else if (comparableCount == 0)
                {
                    FinancialNoteText.Visibility = Visibility.Visible;
                    FinancialNoteText.Text = "There are no order items to compare.";
                }
            }
            catch (OverflowException)
            {
                // Unusually large reference totals must not crash the existing action dialog.
                FinancialNetLabel.Text = "Net price difference";
                FinancialPercentText.Visibility = Visibility.Collapsed;
                FinancialReferenceText.Text = "Not available";
                FinancialIncreasesText.Text = "Not available";
                FinancialSavingsText.Text = "Not available";
                FinancialNetText.Text = "Not available";
                FinancialNoteText.Visibility = Visibility.Visible;
                FinancialNoteText.Text = "Reference calculation exceeds the supported numeric range. Review individual item prices.";
            }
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
