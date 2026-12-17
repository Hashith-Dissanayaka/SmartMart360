using SmartMart360.Core.Services.Business.MasterData;
using Xunit;

namespace SmartMart360.Tests.Business.MasterData
{
    public class BrandValidationServiceTests
    {
        [Fact]
        public void ValidNameIsAccepted()
        {
            string result =
                BrandValidationService.ValidateBrandName("Samsung");

            Assert.Equal("", result);
        }

        [Fact]
        public void EmptyNameIsRejected()
        {
            string result =
                BrandValidationService.ValidateBrandName("");

            Assert.Equal("Brand name is required.", result);
        }

        [Fact]
        public void WhitespaceNameIsRejected()
        {
            string result =
                BrandValidationService.ValidateBrandName("   ");

            Assert.Equal("Brand name is required.", result);
        }

        [Fact]
        public void NullNameIsRejected()
        {
            string result =
                BrandValidationService.ValidateBrandName(null);

            Assert.Equal("Brand name is required.", result);
        }

        [Fact]
        public void MaximumLengthNameIsAccepted()
        {
            string name = new string('A', 100);

            string result =
                BrandValidationService.ValidateBrandName(name);

            Assert.Equal("", result);
        }

        [Fact]
        public void LongNameIsRejected()
        {
            string name = new string('A', 101);

            string result =
                BrandValidationService.ValidateBrandName(name);

            Assert.Equal(
                "Brand name must not exceed 100 characters.",
                result);
        }

        [Fact]
        public void BrandNameIsTrimmed()
        {
            string result =
                BrandValidationService.NormalizeName("  Samsung  ");

            Assert.Equal("Samsung", result);
        }

        [Fact]
        public void ValidNameWithSpacesIsAccepted()
        {
            string result =
                BrandValidationService.ValidateBrandName("  Samsung  ");

            Assert.Equal("", result);
        }
    }
}
