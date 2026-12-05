
using System.ComponentModel.DataAnnotations;

namespace NAU_BOOKS.Web.ViewModels
{
    public class CheckoutViewModel
    {
        [Required(ErrorMessage = "Validation.Required")]
        [Display(Name = "Họ và tên người nhận")]
        public string CustomerName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        [Phone(ErrorMessage = "Validation.InvalidPhone")]
        public string Phone { get; set; } = string.Empty;

        [EmailAddress(ErrorMessage = "Validation.InvalidEmail")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        public string Address { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        public string Province { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        public string Ward { get; set; } = string.Empty;

        public string Note { get; set; } = string.Empty;

        [Required(ErrorMessage = "Validation.Required")]
        public string PaymentMethod { get; set; } = "COD";

        public string? VoucherCode { get; set; }

        public decimal VoucherDiscount { get; set; }

        public decimal ShippingFee { get; set; }

        public string? VoucherMessage { get; set; }

        // Dữ liệu chỉ dùng để hiển thị, không nhận giá từ trình duyệt
        public List<CartLineViewModel> Items { get; set; } = new();

        public decimal Subtotal => Items.Sum(x => x.Subtotal);

        public decimal TotalAmount =>
            Math.Max(0, Subtotal + ShippingFee - VoucherDiscount);
        public int TotalQuantity => Items.Sum(x => x.Quantity);
    }
}
