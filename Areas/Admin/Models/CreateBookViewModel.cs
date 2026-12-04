
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace NAU_BOOKS.Web.Areas.Admin.Models
{
    public class CreateBookViewModel
    {
        [Required(ErrorMessage = "Vui lòng nhập tên sách.")]
        [StringLength(200, ErrorMessage = "Tên sách không được vượt quá 200 ký tự.")]
        [Display(Name = "Tên sách")]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập tên tác giả.")]
        [StringLength(150)]
        [Display(Name = "Tác giả")]
        public string Author { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng chọn danh mục.")]
        [Display(Name = "Danh mục")]
        public string Category { get; set; } = string.Empty;

        [BindNever]
        public IReadOnlyList<SelectListItem> Categories { get; set; } = Array.Empty<SelectListItem>();

        [StringLength(150)]
        [Display(Name = "Nhà xuất bản")]
        public string? Publisher { get; set; } = string.Empty;

        [StringLength(30)]
        [Display(Name = "ISBN")]
        public string? ISBN { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập mô tả sách.")]
        [StringLength(3000)]
        [Display(Name = "Mô tả")]
        public string Description { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập giá bán.")]
        [Range(typeof(decimal), "1", "1000000000",
            ErrorMessage = "Giá bán phải lớn hơn 0.")]
        [Display(Name = "Giá bán")]
        public decimal Price { get; set; }

        [Range(typeof(decimal), "0", "1000000000",
            ErrorMessage = "Giá gốc không hợp lệ.")]
        [Display(Name = "Giá gốc")]
        public decimal OriginalPrice { get; set; }

        [Range(0, 1000000,
            ErrorMessage = "Số lượng tồn kho không hợp lệ.")]
        [Display(Name = "Số lượng tồn kho")]
        public int Stock { get; set; }

        [Display(Name = "Sách nổi bật")]
        public bool IsFeatured { get; set; }

        [Required(ErrorMessage = "Vui lòng chọn ảnh bìa sách.")]
        [Display(Name = "Ảnh bìa")]
        public IFormFile? ImageFile { get; set; }
    }
}
