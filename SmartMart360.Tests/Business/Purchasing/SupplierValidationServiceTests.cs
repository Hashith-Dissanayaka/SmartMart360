using SmartMart360.Core.Models.Business.Purchasing;
using SmartMart360.Core.Services.Business.Purchasing;
using Xunit;

namespace SmartMart360.Tests.Business.Purchasing
{
    public class SupplierValidationServiceTests
    {
        private Supplier CreateSupplier()
        {
            return new Supplier { SupplierName = "ABC Wholesale", DefaultCreditDays = 30 };
        }

        [Fact]
        public void NullSupplierRejected()
        {
            Assert.NotEqual("", SupplierValidationService.ValidateSupplier(null));
        }

        [Fact]
        public void MinimalSupplierAccepted()
        {
            Assert.Equal("", SupplierValidationService.ValidateSupplier(CreateSupplier()));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void EmptyNameRejected(string name)
        {
            Supplier supplier = CreateSupplier();
            supplier.SupplierName = name;
            Assert.NotEqual("", SupplierValidationService.ValidateSupplier(supplier));
        }

        [Theory]
        [InlineData(150, true)]
        [InlineData(151, false)]
        public void NameLengthChecked(int length, bool valid)
        {
            Supplier supplier = CreateSupplier();
            supplier.SupplierName = new string('A', length);
            Assert.Equal(valid, SupplierValidationService.ValidateSupplier(supplier) == "");
        }

        [Theory]
        [InlineData(-1, false)]
        [InlineData(0, true)]
        [InlineData(30, true)]
        [InlineData(365, true)]
        [InlineData(366, false)]
        public void CreditDaysChecked(int days, bool valid)
        {
            Supplier supplier = CreateSupplier();
            supplier.DefaultCreditDays = days;
            Assert.Equal(valid, SupplierValidationService.ValidateSupplier(supplier) == "");
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData("   ", true)]
        [InlineData("sales@example.com", true)]
        [InlineData("  sales@example.com  ", true)]
        [InlineData("invalid-email", false)]
        [InlineData("kamal@gmail", false)]
        [InlineData("sales@localhost", false)]
        [InlineData("sales@example.com.", false)]
        [InlineData("sales@127.0.0.1", false)]
        [InlineData("sales@example.co.uk", true)]
        [InlineData("sales@", false)]
        [InlineData("Sales <sales@example.com>", false)]
        [InlineData("a@example.com,b@example.com", false)]
        public void EmailFormatChecked(string? email, bool valid)
        {
            Supplier supplier = CreateSupplier();
            supplier.Email = email;
            Assert.Equal(valid, SupplierValidationService.ValidateSupplier(supplier) == "");
        }

        [Theory]
        [InlineData("ContactPerson", 100)]
        [InlineData("Phone", 30)]
        [InlineData("Address", 500)]
        [InlineData("TaxRegistrationNumber", 50)]
        [InlineData("Notes", 500)]
        public void OptionalFieldLengthChecked(string field, int maximum)
        {
            Supplier supplier = CreateSupplier();
            SetOptionalField(supplier, field, new string('A', maximum));
            Assert.Equal("", SupplierValidationService.ValidateSupplier(supplier));
            SetOptionalField(supplier, field, new string('A', maximum + 1));
            Assert.NotEqual("", SupplierValidationService.ValidateSupplier(supplier));
        }

        [Fact]
        public void OverlongEmailRejected()
        {
            Supplier supplier = CreateSupplier();
            supplier.Email = new string('a', 151) + "@example.com";
            Assert.NotEqual("", SupplierValidationService.ValidateSupplier(supplier));
        }

        [Fact]
        public void WhitespaceTrimmedAndBlankFieldsBecomeNull()
        {
            Supplier supplier = CreateSupplier();
            supplier.SupplierName = "  ABC Wholesale  ";
            supplier.ContactPerson = "  John  ";
            supplier.Phone = "  0771234567  ";
            supplier.Email = "  sales@example.com  ";
            supplier.Address = "   ";
            supplier.TaxRegistrationNumber = "";
            supplier.Notes = null;
            Assert.Equal("", SupplierValidationService.ValidateSupplier(supplier));
            SupplierValidationService.NormalizeSupplier(supplier);
            Assert.Equal("ABC Wholesale", supplier.SupplierName);
            Assert.Equal("John", supplier.ContactPerson);
            Assert.Equal("0771234567", supplier.Phone);
            Assert.Equal("sales@example.com", supplier.Email);
            Assert.Null(supplier.Address);
            Assert.Null(supplier.TaxRegistrationNumber);
            Assert.Null(supplier.Notes);
        }

        [Fact]
        public void InternationalPhonePreserved()
        {
            Supplier supplier = CreateSupplier();
            supplier.Phone = " +94 77 123 4567 ";
            Assert.Equal("", SupplierValidationService.ValidateSupplier(supplier));
            SupplierValidationService.NormalizeSupplier(supplier);
            Assert.Equal("+94 77 123 4567", supplier.Phone);
        }

        [Fact]
        public void SupplierDefaultsMatchDatabase()
        {
            Supplier supplier = new Supplier();
            Assert.Equal(0, supplier.SupplierId);
            Assert.Equal(0, supplier.DefaultCreditDays);
            Assert.True(supplier.IsActive);
        }

        private void SetOptionalField(Supplier supplier, string field, string value)
        {
            if (field == "ContactPerson") supplier.ContactPerson = value;
            else if (field == "Phone") supplier.Phone = value;
            else if (field == "Address") supplier.Address = value;
            else if (field == "TaxRegistrationNumber") supplier.TaxRegistrationNumber = value;
            else if (field == "Notes") supplier.Notes = value;
        }
    }
}
