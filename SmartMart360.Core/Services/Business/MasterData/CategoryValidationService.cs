namespace SmartMart360.Core.Services.Business.MasterData
{
    public static class CategoryValidationService
    {
        public static string NormalizeName(string? categoryName)
        {
            if (categoryName == null)
            {
                return "";
            }

            return categoryName.Trim();
        }

        public static string ValidateCategoryName(string? categoryName)
        {
            string name = NormalizeName(categoryName);

            if (string.IsNullOrWhiteSpace(name))
            {
                return "Category name is required.";
            }

            if (name.Length > 100)
            {
                return "Category name must not exceed 100 characters.";
            }

            return "";
        }
    }
}