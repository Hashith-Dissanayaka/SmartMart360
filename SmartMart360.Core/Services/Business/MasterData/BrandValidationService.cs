namespace SmartMart360.Core.Services.Business.MasterData
{
    public static class BrandValidationService
    {
        public static string NormalizeName(string? brandName)
        {
            if (brandName == null)
            {
                return "";
            }

            return brandName.Trim();
        }

        public static string ValidateBrandName(string? brandName)
        {
            string name = NormalizeName(brandName);

            if (string.IsNullOrWhiteSpace(name))
            {
                return "Brand name is required.";
            }

            if (name.Length > 100)
            {
                return "Brand name must not exceed 100 characters.";
            }

            return "";
        }
    }
}
