using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using Xunit;

namespace SmartMart360.Tests.Business.Purchasing
{
    public class PurchaseOrderVarianceRulesTests
    {
        [Theory]
        [InlineData(100, 100, false)]
        [InlineData(100, 101, true)]
        [InlineData(100, 99, true)]
        [InlineData(0, 100, true)]
        public void PriceReviewDetectsAllDifferences(int reference, int quote, bool expected)
        {
            Assert.Equal(expected, PurchaseOrderVarianceRules.NeedsPriceReview(new PurchaseOrderItem { ReferencePurchaseCost = reference, OrderPurchaseCost = quote }));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void PriceChangeRequiresReason(string? reason)
        {
            Assert.NotEqual("", PurchaseOrderVarianceRules.ValidatePrice(new PurchaseOrderItem { ReferencePurchaseCost = 100, OrderPurchaseCost = 101, PriceChangeReason = reason }));
        }

        [Fact]
        public void PriceReasonTooLongIsRejected()
        {
            Assert.NotEqual("", PurchaseOrderVarianceRules.ValidatePrice(new PurchaseOrderItem { ReferencePurchaseCost = 100, OrderPurchaseCost = 101, PriceChangeReason = new string('x', 501) }));
        }

        [Fact]
        public void UnchangedPriceRejectsStaleReason()
        {
            Assert.NotEqual("", PurchaseOrderVarianceRules.ValidatePrice(new PurchaseOrderItem { ReferencePurchaseCost = 100, OrderPurchaseCost = 100, PriceChangeReason = "Old quote" }));
        }

        [Fact]
        public void MissingReferenceRequiresReason()
        {
            Assert.NotEqual("", PurchaseOrderVarianceRules.ValidatePrice(new PurchaseOrderItem { ReferencePurchaseCost = 0, OrderPurchaseCost = 100 }));
        }

        [Fact]
        public void LegacyOrderMustBeCorrected()
        {
            Assert.NotEqual("", PurchaseOrderVarianceRules.ValidateApproval(new PurchaseOrder { CreditDays = 30 }, true));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(60)]
        public void ChangedCreditRequiresReason(int days)
        {
            Assert.NotEqual("", PurchaseOrderVarianceRules.Validate(new PurchaseOrder { CreditDays = days, DefaultCreditDaysSnapshot = 30 }));
        }

        [Fact]
        public void ChangedCreditNeedsExplicitAcceptance()
        {
            PurchaseOrder order = new PurchaseOrder { CreditDays = 0, DefaultCreditDaysSnapshot = 30, CreditTermsChangeReason = "Supplier requests cash" };
            Assert.Equal("", PurchaseOrderVarianceRules.Validate(order));
            Assert.NotEqual("", PurchaseOrderVarianceRules.ValidateApproval(order, false));
            Assert.Equal("", PurchaseOrderVarianceRules.ValidateApproval(order, true));
        }

        [Fact]
        public void ChangedPriceNeedsExplicitAcceptance()
        {
            PurchaseOrder order = new PurchaseOrder { CreditDays = 30, DefaultCreditDaysSnapshot = 30 };
            order.Items.Add(new PurchaseOrderItem { ReferencePurchaseCost = 100, OrderPurchaseCost = 101, PriceChangeReason = "New quote" });
            Assert.NotEqual("", PurchaseOrderVarianceRules.ValidateApproval(order, false));
            Assert.Equal("", PurchaseOrderVarianceRules.ValidateApproval(order, true));
        }

        [Fact]
        public void MissingReferenceCanBeAcceptedWithReason()
        {
            PurchaseOrder order = new PurchaseOrder { CreditDays = 30, DefaultCreditDaysSnapshot = 30 };
            order.Items.Add(new PurchaseOrderItem { ReferencePurchaseCost = 0, OrderPurchaseCost = 100, PriceChangeReason = "First supplier quote" });
            Assert.NotEqual("", PurchaseOrderVarianceRules.ValidateApproval(order, false));
            Assert.Equal("", PurchaseOrderVarianceRules.ValidateApproval(order, true));
        }

        [Fact]
        public void UnchangedCreditRejectsStaleReason()
        {
            Assert.NotEqual("", PurchaseOrderVarianceRules.Validate(new PurchaseOrder { CreditDays = 30, DefaultCreditDaysSnapshot = 30, CreditTermsChangeReason = "Old terms" }));
        }

        [Fact]
        public void NoChangesNeedNoExtraAcceptance()
        {
            PurchaseOrder order = new PurchaseOrder { CreditDays = 30, DefaultCreditDaysSnapshot = 30 };
            order.Items.Add(new PurchaseOrderItem { ReferencePurchaseCost = 100, OrderPurchaseCost = 100 });
            Assert.Equal("", PurchaseOrderVarianceRules.ValidateApproval(order, false));
        }
    }
}
