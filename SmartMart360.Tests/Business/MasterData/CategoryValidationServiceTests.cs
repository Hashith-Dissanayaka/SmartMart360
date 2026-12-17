using SmartMart360.Core.Services.Business.MasterData;
using Xunit;

namespace SmartMart360.Tests.Business.MasterData
{
    public class CategoryValidationServiceTests
    {
        [Fact]
        public void ValidNameIsAccepted()
        {
            string result =
                CategoryValidationService.ValidateCategoryName("Grocery");

            Assert.Equal("", result);
        }

        [Fact]
        public void EmptyNameIsRejected()
        {
            string result =
                CategoryValidationService.ValidateCategoryName("");

            Assert.Equal("Category name is required.", result);
        }

        [Fact]
        public void WhitespaceNameIsRejected()
        {
            string result =
                CategoryValidationService.ValidateCategoryName("   ");

            Assert.Equal("Category name is required.", result);
        }

        [Fact]
        public void NullNameIsRejected()
        {
            string result =
                CategoryValidationService.ValidateCategoryName(null);

            Assert.Equal("Category name is required.", result);
        }

        [Fact]
        public void MaximumLengthNameIsAccepted()
        {
            string name = new string('A', 100);

            string result =
                CategoryValidationService.ValidateCategoryName(name);

            Assert.Equal("", result);
        }

        [Fact]
        public void LongNameIsRejected()
        {
            string name = new string('A', 101);

            string result =
                CategoryValidationService.ValidateCategoryName(name);

            Assert.Equal(
                "Category name must not exceed 100 characters.",
                result);
        }

        [Fact]
        public void CategoryNameIsTrimmed()
        {
            string result =
                CategoryValidationService.NormalizeName("  Grocery  ");

            Assert.Equal("Grocery", result);
        }

        [Fact]
        public void ValidNameWithSpacesIsAccepted()
        {
            string result =
                CategoryValidationService.ValidateCategoryName("  Grocery  ");

            Assert.Equal("", result);
        }
    }
}