
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace NAU_BOOKS.Web.Areas.Admin.Models
{
    public class EditBookViewModel
    {
        [Required]
        public string Id { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập tên sách.")]
        [StringLength(200, ErrorMessage = "Tên sách không được vượt quá 200 ký tự.")]
        [Display(Name = "Tên sách")]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập tên tác giả.")]
        [StringLength(150)]
        [Display(Name = "Tác giả")]
        public string Author { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập danh mục.")]
        [StringLength(100)]
        [Display(Name = "Danh mục")]
        public string Category { get; set; } = string.Empty;

        [StringLength(150)]
        [Display(Name = "Nhà xuất bản")]
        public string Publisher { get; set; } = string.Empty;

        [StringLength(30)]
        [Display(Name = "Mã ISBN")]
        public string ISBN { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập mô tả sách.")]
        [Display(Name = "Mô tả")]
        public string Description { get; set; } = string.Empty;

        [Range(0.01, 1000000000, ErrorMessage = "Giá bán phải lớn hơn 0.")]
        [Display(Name = "Giá bán")]
        public decimal Price { get; set; }

        [Range(0, 1000000000, ErrorMessage = "Giá gốc không hợp lệ.")]
        [Display(Name = "Giá gốc")]
        public decimal OriginalPrice { get; set; }

        [Range(0, 1000000, ErrorMessage = "Số lượng tồn kho không hợp lệ.")]
        [Display(Name = "Số lượng tồn kho")]
        public int Stock { get; set; }

        [Display(Name = "Sách nổi bật")]
        public bool IsFeatured { get; set; }

        // Không bắt buộc chọn ảnh mới.
        // Nếu bỏ trống, hệ thống giữ ảnh bìa hiện tại.
        [Display(Name = "Ảnh bìa mới")]
        public IFormFile? ImageFile { get; set; }

        public string CurrentImageUrl { get; set; } = string.Empty;
    }
}
