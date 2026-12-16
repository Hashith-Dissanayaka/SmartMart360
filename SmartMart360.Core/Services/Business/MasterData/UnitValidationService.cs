namespace SmartMart360.Core.Services.Business.MasterData
{
    public static class UnitValidationService
    {
        public static string NormalizeName(string? name)
        {
            if (name == null) return "";
            return name.Trim();
        }

        public static string NormalizeSymbol(string? symbol)
        {
            if (symbol == null) return "";
            return symbol.Trim();
        }

        public static string ValidateUnitName(string? name)
        {
            name = NormalizeName(name);
            if (string.IsNullOrWhiteSpace(name)) return "Unit name is required.";
            if (name.Length > 50) return "Unit name must not exceed 50 characters.";
            return "";
        }

        public static string ValidateUnitSymbol(string? symbol)
        {
            symbol = NormalizeSymbol(symbol);
            if (string.IsNullOrWhiteSpace(symbol)) return "Unit symbol is required.";
            if (symbol.Length > 15) return "Unit symbol must not exceed 15 characters.";
            return "";
        }

        public static string ValidateUnit(string? name, string? symbol)
        {
            string error = ValidateUnitName(name);
            if (error != "") return error;
            return ValidateUnitSymbol(symbol);
        }
    }
}
