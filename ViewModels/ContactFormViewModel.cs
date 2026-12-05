using System.ComponentModel.DataAnnotations;

namespace NAU_BOOKS.Web.ViewModels;

public sealed class ContactFormViewModel
{
    [Required(ErrorMessage = "Information.Contact.Validation.Required")]
    [StringLength(
        100,
        MinimumLength = 2,
        ErrorMessage = "Information.Contact.Validation.NameLength")]
    [Display(Name = "Information.Contact.Name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Information.Contact.Validation.Required")]
    [EmailAddress(ErrorMessage = "Information.Contact.Validation.Email")]
    [Display(Name = "Information.Contact.Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Information.Contact.Validation.Required")]
    [RegularExpression(
        @"^\+?[0-9()\-\s]{7,20}$",
        ErrorMessage = "Information.Contact.Validation.Phone")]
    [Display(Name = "Information.Contact.Phone")]
    public string Phone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Information.Contact.Validation.Required")]
    [StringLength(
        120,
        MinimumLength = 3,
        ErrorMessage = "Information.Contact.Validation.SubjectLength")]
    [Display(Name = "Information.Contact.Subject")]
    public string Subject { get; set; } = string.Empty;

    [Required(ErrorMessage = "Information.Contact.Validation.Required")]
    [StringLength(
        4000,
        MinimumLength = 10,
        ErrorMessage = "Information.Contact.Validation.MessageLength")]
    [Display(Name = "Information.Contact.Message")]
    public string Message { get; set; } = string.Empty;
}
