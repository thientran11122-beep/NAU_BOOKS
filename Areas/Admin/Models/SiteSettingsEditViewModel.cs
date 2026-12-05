using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace NAU_BOOKS.Web.Areas.Admin.Models
{
    public sealed class SiteSettingsEditViewModel
    {
        [Required(ErrorMessage = "Vui lòng nhập tên website.")]
        [StringLength(100)]
        public string WebsiteName { get; set; } = "NAU BOOKS";

        [StringLength(200)]
        public string Slogan { get; set; } = string.Empty;

        [StringLength(500)]
        public string Description { get; set; } = string.Empty;

        [StringLength(30)]
        public string Hotline { get; set; } = string.Empty;

        [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
        [StringLength(254)]
        public string Email { get; set; } = string.Empty;

        [StringLength(300)]
        public string Address { get; set; } = string.Empty;

        [StringLength(150)]
        public string WorkingHours { get; set; } = string.Empty;

        [Url(ErrorMessage = "Đường dẫn Facebook không hợp lệ.")]
        [StringLength(500)]
        public string FacebookUrl { get; set; } = string.Empty;

        [Url(ErrorMessage = "Đường dẫn Zalo không hợp lệ.")]
        [StringLength(500)]
        public string ZaloUrl { get; set; } = string.Empty;

        [Url(ErrorMessage = "Đường dẫn TikTok không hợp lệ.")]
        [StringLength(500)]
        public string TikTokUrl { get; set; } = string.Empty;

        [StringLength(1000)]
        public string FooterText { get; set; } = string.Empty;

        [Range(typeof(decimal), "0", "100000000")]
        public decimal ShippingFee { get; set; }

        [Range(typeof(decimal), "0", "1000000000")]
        public decimal MinimumOrderValue { get; set; }

        public bool MaintenanceMode { get; set; }

        public bool BankTransferEnabled { get; set; }

        [StringLength(100)]
        public string BankName { get; set; } = string.Empty;

        [RegularExpression(@"^\d{6}$", ErrorMessage = "Mã BIN ngân hàng phải gồm 6 chữ số.")]
        public string BankBin { get; set; } = string.Empty;

        [RegularExpression(@"^[A-Za-z0-9-]{5,30}$",
            ErrorMessage = "Số tài khoản phải gồm 5–30 ký tự chữ, số hoặc dấu gạch ngang.")]
        public string BankAccountNumber { get; set; } = string.Empty;

        [StringLength(120)]
        public string BankAccountName { get; set; } = string.Empty;

        [StringLength(80)]
        public string BankTransferContentTemplate { get; set; } = "NAUBOOKS {OrderCode}";

        [ValidateNever]
        public string LogoUrl { get; set; } = string.Empty;

        [ValidateNever]
        public string FaviconUrl { get; set; } = string.Empty;

        public IFormFile? LogoFile { get; set; }

        public IFormFile? FaviconFile { get; set; }
    }
}
