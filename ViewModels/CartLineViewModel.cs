
namespace NAU_BOOKS.Web.ViewModels
{
    public class CartLineViewModel
    {
        public string BookId { get; set; } = string.Empty;

        public string CategoryId { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public string Author { get; set; } = string.Empty;

        public string ImageUrl { get; set; } = string.Empty;

        public decimal Price { get; set; }

        public decimal OriginalPrice { get; set; }

        public int Stock { get; set; }

        public int Quantity { get; set; }

        public bool IsFlashSale { get; set; }

        public int? RemainingFlashSaleQuantity { get; set; }

        public decimal Subtotal => Price * Quantity;
    }
}
