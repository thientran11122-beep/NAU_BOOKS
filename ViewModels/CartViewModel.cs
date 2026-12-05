
namespace NAU_BOOKS.Web.ViewModels
{
    public class CartViewModel
    {
        public List<CartLineViewModel> Items { get; set; } = new();

        public string? VoucherCode { get; set; }

        public decimal VoucherDiscount { get; set; }

        public decimal ShippingFee { get; set; }

        public string? VoucherMessage { get; set; }

        public int TotalQuantity => Items.Sum(x => x.Quantity);

        public decimal TotalPrice => Items.Sum(x => x.Subtotal);

        public decimal FinalAmount =>
            Math.Max(0, TotalPrice + ShippingFee - VoucherDiscount);
    }
}
