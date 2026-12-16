using System;
using SmartMart360.Core.Services.Business.Finance;
using Xunit;

namespace SmartMart360.Tests.Business.Finance
{
    public class ExpenseRulesTests
    {
        private static readonly DateTime Today = new DateTime(2026, 12, 16);

        private string Validate(string? category = "Electricity", decimal amount = 100.50m,
            DateTime? date = null, string? description = "Test bill", string? method = "Cash", string? reference = null)
        {
            return ExpenseRules.ValidateExpense(category, amount, date ?? Today, description, method, reference, Today);
        }

        [Theory]
        [InlineData("Electricity")]
        [InlineData("Water")]
        [InlineData("Rent")]
        [InlineData("Salaries")]
        [InlineData("Transport")]
        [InlineData("Maintenance")]
        [InlineData("Other")]
        public void ValidCategoryAccepted(string category) { Assert.Equal("", Validate(category: category)); }

        [Theory]
        [InlineData("Cash")]
        [InlineData("Bank Transfer")]
        [InlineData("Card")]
        [InlineData("Cheque")]
        public void ValidMethodAccepted(string method) { Assert.Equal("", Validate(method: method)); }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Inventory Purchases")]
        [InlineData("electricity")]
        public void InvalidCategoryRejected(string? category) { Assert.NotEmpty(Validate(category: category)); }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Credit")]
        public void InvalidMethodRejected(string? method) { Assert.NotEmpty(Validate(method: method)); }

        [Theory]
        [InlineData("0")]
        [InlineData("-10")]
        [InlineData("1.001")]
        [InlineData("1.000")]
        [InlineData("10000000000.00")]
        [InlineData("abc")]
        [InlineData("")]
        [InlineData("1,000.00")]
        [InlineData("1e3")]
        public void InvalidAmountInputRejected(string input)
        {
            Assert.NotEmpty(ExpenseRules.ParseAmount(input, out _));
        }

        [Theory]
        [InlineData("0.01")]
        [InlineData("1")]
        [InlineData("1250.50")]
        [InlineData("9999999999.99")]
        [InlineData(" 10.25 ")]
        public void ValidAmountInputAccepted(string input)
        {
            Assert.Equal("", ExpenseRules.ParseAmount(input, out decimal amount));
            Assert.True(amount > 0);
        }

        [Fact]
        public void DirectDecimalValidationEnforced()
        {
            Assert.NotEmpty(Validate(amount: 1.001m));
            Assert.NotEmpty(Validate(amount: 0m));
            Assert.NotEmpty(Validate(amount: 10000000000m));
            Assert.Equal("", Validate(amount: ExpenseRules.MaximumAmount));
        }

        [Fact]
        public void DateValidation()
        {
            Assert.Equal("", Validate(date: Today));
            Assert.Equal("", Validate(date: Today.AddDays(-1)));
            Assert.NotEmpty(Validate(date: Today.AddDays(1)));
            Assert.NotEmpty(Validate(date: new DateTime(999, 12, 31)));
            Assert.NotEmpty(ExpenseRules.ValidateExpense("Rent", 1m, null, "Test", "Cash", null, Today));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void BlankDescriptionRejected(string? description) { Assert.NotEmpty(Validate(description: description)); }

        [Fact]
        public void TextLimitsAndNormalization()
        {
            Assert.Equal("", Validate(description: " " + new string('a', 500) + " "));
            Assert.NotEmpty(Validate(description: new string('a', 501)));
            Assert.Equal("", Validate(reference: new string('a', 100)));
            Assert.NotEmpty(Validate(reference: new string('a', 101)));
            Assert.Equal("", Validate(reference: "  "));
            Assert.Equal("ref", ExpenseRules.Normalize(" ref "));
            Assert.Equal("", ExpenseRules.Normalize(null));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void MissingReasonRejected(string? reason) { Assert.NotEmpty(ExpenseRules.ValidateReason(reason)); }

        [Fact]
        public void ReasonLimits()
        {
            Assert.Equal("", ExpenseRules.ValidateReason(" " + new string('r', 500) + " "));
            Assert.NotEmpty(ExpenseRules.ValidateReason(new string('r', 501)));
        }
    }
}
