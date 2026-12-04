using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels
{
    public class ChangePasswordViewModel
    {
        [Required(ErrorMessage = "Validation.Required")]
        [DataType(DataType.Password)]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "Validation.PasswordMinLength")]
        [DataType(DataType.Password)]
        public string NewPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [Compare(nameof(NewPassword), ErrorMessage = "Validation.PasswordMismatch")]
        [DataType(DataType.Password)]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    public class CustomerAddressFormViewModel
    {
        public string? AddressId { get; set; }

        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(100)]
        public string RecipientName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [Phone(ErrorMessage = "Validation.InvalidPhone")]
        [StringLength(30)]
        public string Phone { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(100)]
        public string Province { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(100)]
        public string District { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(100)]
        public string Ward { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(250)]
        public string StreetAddress { get; set; } = string.Empty;

        public bool IsDefault { get; set; }
    }

    public class AddressBookViewModel
    {
        public List<CustomerAddress> Addresses { get; set; } = new();
        public CustomerAddressFormViewModel Form { get; set; } = new();
    }

    public class InvoiceInformationViewModel
    {
        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(150)]
        public string Name { get; set; } = string.Empty;

        [StringLength(30)]
        [RegularExpression(@"^[\p{L}\p{N}\-\. ]*$", ErrorMessage = "Validation.InvalidTaxNumber")]
        public string TaxNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(250)]
        public string Address { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [EmailAddress(ErrorMessage = "Validation.InvalidEmail")]
        [StringLength(254)]
        public string Email { get; set; } = string.Empty;
    }

    public class VoucherWalletViewModel
    {
        public decimal CartTotal { get; set; }
        public List<VoucherWalletEntryViewModel> Vouchers { get; set; } = new();
    }

    public class VoucherWalletEntryViewModel
    {
        public CustomerVoucher Voucher { get; set; } = new();
        public string Category { get; set; } = string.Empty;
        public bool CanApplyToCart { get; set; }
        public string EligibilityMessage { get; set; } = string.Empty;
    }

    public class FavoriteBookEntryViewModel
    {
        public Book Book { get; set; } = new();
        public DateTime AddedAt { get; set; }
    }

    public class FavoriteBooksViewModel
    {
        public List<FavoriteBookEntryViewModel> Books { get; set; } = new();
    }
}
