using SmartMart360.Core.Services;
using Xunit;

namespace SmartMart360.Tests
{
    public class UserValidationServiceTests
    {
        [Fact]
        public void ValidDetailsAreAccepted()
        {
            string result = UserValidationService.ValidateUserDetails(
                "Test User", "test01", "Cashier");
            Assert.Equal("", result);
        }

        [Fact]
        public void AllFourRolesAreAccepted()
        {
            Assert.Equal("", UserValidationService.ValidateUserDetails("Test User", "test01", "Admin"));
            Assert.Equal("", UserValidationService.ValidateUserDetails("Test User", "test01", "Manager"));
            Assert.Equal("", UserValidationService.ValidateUserDetails("Test User", "test01", "Cashier"));
            Assert.Equal("", UserValidationService.ValidateUserDetails("Test User", "test01", "Stock Keeper"));
        }

        [Fact]
        public void InvalidRoleIsRejected()
        {
            string result = UserValidationService.ValidateUserDetails("Test User", "test01", "Guest");
            Assert.Equal("Select a valid role.", result);
        }

        [Fact]
        public void EmptyFullNameIsRejected()
        {
            string result = UserValidationService.ValidateUserDetails(" ", "test01", "Cashier");
            Assert.Equal("Full name is required.", result);
        }

        [Fact]
        public void LongFullNameIsRejected()
        {
            string result = UserValidationService.ValidateUserDetails(new string('A', 101), "test01", "Cashier");
            Assert.Equal("Full name must not exceed 100 characters.", result);
        }

        [Fact]
        public void EmptyUsernameIsRejected()
        {
            string result = UserValidationService.ValidateUserDetails("Test User", " ", "Cashier");
            Assert.Equal("Username is required.", result);
        }

        [Fact]
        public void LongUsernameIsRejected()
        {
            string result = UserValidationService.ValidateUserDetails("Test User", new string('a', 51), "Cashier");
            Assert.Equal("Username must not exceed 50 characters.", result);
        }

        [Fact]
        public void MaximumNameAndUsernameLengthsAreAccepted()
        {
            string result = UserValidationService.ValidateUserDetails(new string('A', 100), new string('a', 50), "Cashier");
            Assert.Equal("", result);
        }

        [Fact]
        public void ValidPasswordIsAccepted()
        {
            string result = UserValidationService.ValidatePassword("Smart123", "Smart123");
            Assert.Equal("", result);
        }

        [Fact]
        public void EmptyPasswordIsRejected()
        {
            string result = UserValidationService.ValidatePassword("", "");
            Assert.Equal("Password is required.", result);
        }

        [Fact]
        public void SpacesOnlyPasswordIsRejected()
        {
            string result = UserValidationService.ValidatePassword("        ", "        ");
            Assert.Equal("Password is required.", result);
        }

        [Fact]
        public void ShortPasswordIsRejected()
        {
            string result = UserValidationService.ValidatePassword("abc1234", "abc1234");
            Assert.Equal("Password must contain at least 8 characters.", result);
        }

        [Fact]
        public void SeventyTwoBytePasswordIsAccepted()
        {
            string password = new string('a', 72);
            Assert.Equal("", UserValidationService.ValidatePassword(password, password));
        }

        [Fact]
        public void PasswordOverSeventyTwoBytesIsRejected()
        {
            string password = new string('ක', 25);
            string result = UserValidationService.ValidatePassword(password, password);
            Assert.Equal("Password must not exceed 72 UTF-8 bytes.", result);
        }

        [Fact]
        public void EmptyConfirmPasswordIsRejected()
        {
            string result = UserValidationService.ValidatePassword("Smart123", "");
            Assert.Equal("Confirm password is required.", result);
        }

        [Fact]
        public void DifferentPasswordsAreRejected()
        {
            string result = UserValidationService.ValidatePassword("Smart123", "smart123");
            Assert.Equal("Passwords do not match.", result);
        }
    }
}
