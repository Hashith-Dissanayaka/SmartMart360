using System;
using System.Net.Mail;
using SmartMart360.Core.Models.Business.Purchasing;

namespace SmartMart360.Core.Services.Business.Purchasing
{
    public static class SupplierValidationService
    {
        // Validate before normalization and database persistence.
        // An empty result means the supplied fields are valid.
        public static string ValidateSupplier(Supplier? supplier)
        {
            if (supplier == null)
                return "Supplier details are required.";
            string nameError = ValidateName(supplier.SupplierName);
            if (nameError != "") return nameError;
            if (ExceedsLength(supplier.ContactPerson, 100))
                return "Contact person must not exceed 100 characters.";
            if (ExceedsLength(supplier.Phone, 30))
                return "Phone must not exceed 30 characters.";
            if (ExceedsLength(supplier.Email, 150))
                return "Email must not exceed 150 characters.";
            if (ExceedsLength(supplier.Address, 500))
                return "Address must not exceed 500 characters.";
            if (ExceedsLength(supplier.TaxRegistrationNumber, 50))
                return "Tax registration number must not exceed 50 characters.";
            if (ExceedsLength(supplier.Notes, 500))
                return "Notes must not exceed 500 characters.";
            string creditError = ValidateCreditDays(supplier.DefaultCreditDays);
            if (creditError != "") return creditError;
            return ValidateEmail(supplier.Email);
        }

        public static string ValidateName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "Supplier name is required.";
            if (name.Trim().Length > 150)
                return "Supplier name must not exceed 150 characters.";
            return "";
        }

        public static string ValidateCreditDays(int days)
        {
            if (days < 0 || days > 365)
                return "Credit days must be between 0 and 365.";
            return "";
        }

        // Business policy: optional email, but supplied addresses must use a dotted DNS domain.
        // Format validation only; it does not verify that the mailbox exists.
        public static string ValidateEmail(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            string email = value.Trim();
            if (email.Length > 150) return "Email must not exceed 150 characters.";
            if (!MailAddress.TryCreate(email, out MailAddress? address) ||
                address == null ||
                !string.Equals(address.Address, email, StringComparison.Ordinal) ||
                !address.Host.Contains('.') || address.Host.EndsWith(".") ||
                Uri.CheckHostName(address.Host) != UriHostNameType.Dns)
            {
                return "Enter a valid email address (e.g. sales@example.com).";
            }
            return "";
        }

        // Call after successful validation, before saving the supplier.
        public static void NormalizeSupplier(Supplier supplier)
        {
            supplier.SupplierName = supplier.SupplierName.Trim();
            supplier.ContactPerson = NormalizeOptional(supplier.ContactPerson);
            supplier.Phone = NormalizeOptional(supplier.Phone);
            supplier.Email = NormalizeOptional(supplier.Email);
            supplier.Address = NormalizeOptional(supplier.Address);
            supplier.TaxRegistrationNumber = NormalizeOptional(supplier.TaxRegistrationNumber);
            supplier.Notes = NormalizeOptional(supplier.Notes);
        }

        private static bool ExceedsLength(string? value, int maximum)
        {
            return value != null && value.Trim().Length > maximum;
        }

        private static string? NormalizeOptional(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            return value.Trim();
        }
    }
}
