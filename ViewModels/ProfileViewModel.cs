
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace NAU_BOOKS.Web.ViewModels
{
    public class ProfileViewModel
    {
        public string? Id { get; set; }

        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(100)]
        [Display(Name = "Họ và tên")]
        public string FullName { get; set; } = string.Empty;

        [EmailAddress(ErrorMessage = "Validation.InvalidEmail")]
        [Display(Name = "Email")]
        public string Email { get; set; } = string.Empty;

        [Phone(ErrorMessage = "Validation.InvalidPhone")]
        [Display(Name = "Số điện thoại")]
        public string Phone { get; set; } = string.Empty;

        [Display(Name = "Giới tính")]
        public string Gender { get; set; } = string.Empty;

        [DataType(DataType.Date)]
        [Display(Name = "Ngày sinh")]
        public DateTime? DateOfBirth { get; set; }

        public string AvatarUrl { get; set; } = string.Empty;

        [ValidateNever]
        public IFormFile? AvatarFile { get; set; }
    }
}
