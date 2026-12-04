using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Areas.Admin.Models;

public sealed class ChristmasEditViewModel
{
    public string? Id { get; set; }
    public long ExpectedUpdatedAtTicks { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên nội bộ chiến dịch.")]
    [StringLength(100, ErrorMessage = "Tên chiến dịch tối đa 100 ký tự.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập tiêu đề hiển thị.")]
    [StringLength(140, ErrorMessage = "Tiêu đề hiển thị tối đa 140 ký tự.")]
    public string DisplayTitle { get; set; } = string.Empty;

    [StringLength(600, ErrorMessage = "Mô tả ngắn tối đa 600 ký tự.")]
    public string ShortDescription { get; set; } = string.Empty;

    public List<string> HeroBannerUrls { get; set; } = new();
    public List<IFormFile> HeroBannerFiles { get; set; } = new();
    public string? DecorationImageUrl { get; set; }
    public IFormFile? DecorationImageFile { get; set; }
    public bool RemoveDecorationImage { get; set; }
    public string? PromotionBannerUrl { get; set; }
    public IFormFile? PromotionBannerFile { get; set; }
    public bool RemovePromotionBanner { get; set; }

    [Display(Name = "Bắt đầu")]
    public DateTime StartsAtLocal { get; set; }

    [Display(Name = "Kết thúc")]
    public DateTime EndsAtLocal { get; set; }

    [Range(0, 100000, ErrorMessage = "Thứ tự ưu tiên không hợp lệ.")]
    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    [Range(1, int.MaxValue, ErrorMessage = "Số lượng hiển thị phải lớn hơn 0 hoặc để trống.")]
    public int? ProductDisplayLimit { get; set; } = 8;

    public List<ChristmasCategoryInputViewModel> Categories { get; set; } = new();
    public List<ChristmasProductInputViewModel> Products { get; set; } = new();

    [ValidateNever]
    public List<Book> SelectedBooks { get; set; } = new();

    [ValidateNever]
    public List<Category> BookCategories { get; set; } = new();
}

public sealed class ChristmasCategoryInputViewModel
{
    [Required]
    public string Id { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập tên danh mục.")]
    [StringLength(60, ErrorMessage = "Tên danh mục tối đa 60 ký tự.")]
    public string Name { get; set; } = string.Empty;

    public string? ImageUrl { get; set; }
    public IFormFile? ImageFile { get; set; }
    public bool RemoveImage { get; set; }

    public string? BookCategoryId { get; set; }

    [Range(0, 100000, ErrorMessage = "Thứ tự danh mục không hợp lệ.")]
    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class ChristmasProductInputViewModel
{
    [Required]
    public string BookId { get; set; } = string.Empty;

    public string? ChristmasCategoryId { get; set; }

    public bool IsFeatured { get; set; }

    [Range(0, 100000, ErrorMessage = "Thứ tự sản phẩm không hợp lệ.")]
    public int SortOrder { get; set; }
}
