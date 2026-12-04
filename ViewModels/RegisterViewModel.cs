
using System.ComponentModel.DataAnnotations;

namespace NAU_BOOKS.Web.ViewModels
{
    public class RegisterViewModel
    {
        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(100)]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [EmailAddress(ErrorMessage = "Validation.InvalidEmail")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [Phone(ErrorMessage = "Validation.InvalidPhone")]
        public string Phone { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [MinLength(8, ErrorMessage = "Validation.PasswordMinLength")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [Compare(nameof(Password), ErrorMessage = "Validation.PasswordMismatch")]
        [DataType(DataType.Password)]
        public string ConfirmPassword { get; set; } = string.Empty;

        public bool AgreeToTerms { get; set; }
    }
}
