
namespace NAU_BOOKS.Web.ViewModels
{
    public class CartViewModel
    {
        public List<CartLineViewModel> Items { get; set; } = new();

        public int TotalQuantity => Items.Sum(x => x.Quantity);

        public decimal TotalPrice => Items.Sum(x => x.Subtotal);
    }
}
