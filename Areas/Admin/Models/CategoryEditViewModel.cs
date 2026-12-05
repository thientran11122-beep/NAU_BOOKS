using System.ComponentModel.DataAnnotations;

namespace NAU_BOOKS.Web.Areas.Admin.Models;

public sealed class CategoryEditViewModel
{
    public string? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên danh mục.")]
    [StringLength(100, ErrorMessage = "Tên danh mục không được vượt quá 100 ký tự.")]
    [RegularExpression(@"[\p{L}\p{N}].*", ErrorMessage = "Tên danh mục phải chứa chữ cái hoặc số.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "Mô tả không được vượt quá 500 ký tự.")]
    public string Description { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}
