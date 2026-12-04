
using System.ComponentModel.DataAnnotations;

namespace NAU_BOOKS.Web.ViewModels
{
    public class ForgotPasswordViewModel
    {
        [Required(ErrorMessage = "Validation.Required")]
        [EmailAddress(ErrorMessage = "Validation.InvalidEmail")]
        public string Email { get; set; } = string.Empty;
    }
}
