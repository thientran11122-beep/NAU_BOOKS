
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels
{
    public class AdminCustomerDetailsViewModel
    {
        public User Customer { get; set; } = new();

        public List<Order> Orders { get; set; } = new();

        // Tổng số đơn hàng, không tính đơn đã hủy
        public int TotalOrders =>
            Orders.Count(x => x.Status != "Đã hủy");

        // Số đơn đã giao thành công
        public int CompletedOrders =>
            Orders.Count(x => x.Status == "Đã giao hàng");

        // Tổng chi tiêu tính từ các đơn đã giao thành công
        public decimal TotalSpent =>
            Orders
                .Where(x => x.Status == "Đã giao hàng")
                .Sum(x => x.TotalAmount);

        // Tổng số tiền của tất cả đơn chưa bị hủy
        public decimal TotalOrderValue =>
            Orders
                .Where(x => x.Status != "Đã hủy")
                .Sum(x => x.TotalAmount);
    }
}
