
using System.ComponentModel.DataAnnotations;

namespace NAU_BOOKS.Web.ViewModels
{
    public class LoginViewModel
    {
        [Required(ErrorMessage = "Validation.Required")]
        public string EmailOrPhone { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        public bool RememberMe { get; set; }

        public string? ReturnUrl { get; set; }
    }
}
