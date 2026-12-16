using SmartMart360.Core.Services.Business.MasterData;
using Xunit;

namespace SmartMart360.Tests.Business.MasterData
{
    public class UnitValidationServiceTests
    {
        [Fact]
        public void NameValid()
        {
            Assert.Equal("", UnitValidationService.ValidateUnitName("Kilogram"));
        }

        [Fact]
        public void NameNull()
        {
            Assert.Equal("Unit name is required.", UnitValidationService.ValidateUnitName(null));
        }

        [Fact]
        public void NameEmpty()
        {
            Assert.Equal("Unit name is required.", UnitValidationService.ValidateUnitName(""));
        }

        [Fact]
        public void NameWhitespace()
        {
            Assert.Equal("Unit name is required.", UnitValidationService.ValidateUnitName("   "));
        }

        [Fact]
        public void NameMaximum()
        {
            Assert.Equal("", UnitValidationService.ValidateUnitName(new string('A', 50)));
        }

        [Fact]
        public void NameTooLong()
        {
            Assert.Equal("Unit name must not exceed 50 characters.", UnitValidationService.ValidateUnitName(new string('A', 51)));
        }

        [Fact]
        public void NameTrimmedMaximum()
        {
            Assert.Equal("", UnitValidationService.ValidateUnitName("  " + new string('A', 50) + "  "));
        }

        [Fact]
        public void NormalizeNameTrimsAndPreservesCase()
        {
            Assert.Equal("Kilogram", UnitValidationService.NormalizeName("  Kilogram  "));
        }

        [Fact]
        public void SymbolValid()
        {
            Assert.Equal("", UnitValidationService.ValidateUnitSymbol("kg"));
        }

        [Fact]
        public void SymbolNull()
        {
            Assert.Equal("Unit symbol is required.", UnitValidationService.ValidateUnitSymbol(null));
        }

        [Fact]
        public void SymbolEmpty()
        {
            Assert.Equal("Unit symbol is required.", UnitValidationService.ValidateUnitSymbol(""));
        }

        [Fact]
        public void SymbolWhitespace()
        {
            Assert.Equal("Unit symbol is required.", UnitValidationService.ValidateUnitSymbol("   "));
        }

        [Fact]
        public void SymbolMaximum()
        {
            Assert.Equal("", UnitValidationService.ValidateUnitSymbol(new string('A', 15)));
        }

        [Fact]
        public void SymbolTooLong()
        {
            Assert.Equal("Unit symbol must not exceed 15 characters.", UnitValidationService.ValidateUnitSymbol(new string('A', 16)));
        }

        [Fact]
        public void SymbolTrimmedMaximum()
        {
            Assert.Equal("", UnitValidationService.ValidateUnitSymbol("  " + new string('A', 15) + "  "));
        }

        [Fact]
        public void NormalizeSymbolTrimsAndPreservesCase()
        {
            Assert.Equal("kg", UnitValidationService.NormalizeSymbol("  kg  "));
        }

        [Fact]
        public void ValidPairIsAccepted()
        {
            Assert.Equal("", UnitValidationService.ValidateUnit("  Litre  ", "  L  "));
        }

        [Fact]
        public void InvalidSymbolIsRejectedWithValidName()
        {
            Assert.Equal("Unit symbol is required.", UnitValidationService.ValidateUnit("Litre", null));
        }
    }
}
