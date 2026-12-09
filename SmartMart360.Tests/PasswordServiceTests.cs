using SmartMart360.Core.Services;
using Xunit;

namespace SmartMart360.Tests
{
    public class PasswordServiceTests
    {
        [Fact]
        public void CorrectPasswordReturnsTrue()
        {
            string password = "Example@123";

            string hash = PasswordService.HashPassword(password);

            Assert.True(
                PasswordService.VerifyPassword(password, hash));
        }

        [Fact]
        public void WrongPasswordReturnsFalse()
        {
            string hash = PasswordService.HashPassword("Example@123");

            Assert.False(
                PasswordService.VerifyPassword("WrongPassword", hash));
        }

        [Fact]
        public void HashedPasswordIsDifferentFromOriginal()
        {
            string password = "Example@123";

            string hash = PasswordService.HashPassword(password);

            Assert.NotEqual(password, hash);
        }
    }
}