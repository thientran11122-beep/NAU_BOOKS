
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class OrdersController : Controller
    {
        private readonly IMongoCollection<Order> _orders;
        private readonly NotificationService _notificationService;

        private static readonly string[] AllowedStatuses =
        {
            "Chờ xác nhận",
            "Đã xác nhận",
            "Đang giao hàng",
            "Đã giao hàng",
            "Đã hủy"
        };

        public OrdersController(
            MongoDbService mongoDbService,
            NotificationService notificationService)
        {
            _orders = mongoDbService.Database
                .GetCollection<Order>("orders");

            _notificationService = notificationService;
        }

        // DANH SÁCH ĐƠN HÀNG
        [HttpGet]
        public async Task<IActionResult> Index(
            string? status,
            string? keyword)
        {
            var filter = Builders<Order>.Filter.Empty;

            if (!string.IsNullOrWhiteSpace(status) &&
                AllowedStatuses.Contains(status))
            {
                filter &= Builders<Order>.Filter.Eq(
                    x => x.Status, status);
            }

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var safeKeyword = Regex.Escape(keyword.Trim());
                var regex = new BsonRegularExpression(safeKeyword, "i");

                filter &= Builders<Order>.Filter.Or(
                    Builders<Order>.Filter.Regex(x => x.OrderCode, regex),
                    Builders<Order>.Filter.Regex(x => x.CustomerName, regex),
                    Builders<Order>.Filter.Regex(x => x.Phone, regex)
                );
            }

            var orders = await _orders
                .Find(filter)
                .SortByDescending(x => x.CreatedAt)
                .ToListAsync();

            ViewBag.SelectedStatus = status;
            ViewBag.Keyword = keyword;

            ViewBag.TotalOrders = await _orders.CountDocumentsAsync(
                Builders<Order>.Filter.Empty);

            ViewBag.PendingOrders = await _orders.CountDocumentsAsync(
                Builders<Order>.Filter.Eq(x => x.Status, "Chờ xác nhận"));

            ViewBag.ConfirmedOrders = await _orders.CountDocumentsAsync(
                Builders<Order>.Filter.Eq(x => x.Status, "Đã xác nhận"));

            ViewBag.ShippingOrders = await _orders.CountDocumentsAsync(
                Builders<Order>.Filter.Eq(x => x.Status, "Đang giao hàng"));

            ViewBag.CompletedOrders = await _orders.CountDocumentsAsync(
                Builders<Order>.Filter.Eq(x => x.Status, "Đã giao hàng"));

            ViewBag.CancelledOrders = await _orders.CountDocumentsAsync(
                Builders<Order>.Filter.Eq(x => x.Status, "Đã hủy"));

            return View(orders);
        }

        // CHI TIẾT ĐƠN HÀNG
        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return NotFound();

            var order = await _orders
                .Find(x => x.Id == id)
                .FirstOrDefaultAsync();

            if (order == null)
                return NotFound();

            return View(order);
        }

        // CẬP NHẬT TRẠNG THÁI ĐƠN HÀNG
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(
            string id,
            string status,
            string? note)
        {
            if (!ObjectId.TryParse(id, out _))
                return NotFound();

            if (!AllowedStatuses.Contains(status))
            {
                TempData["Error"] = "Trạng thái đơn hàng không hợp lệ.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var order = await _orders
                .Find(x => x.Id == id)
                .FirstOrDefaultAsync();

            if (order == null)
                return NotFound();

            if (order.Status == "Đã giao hàng" ||
                order.Status == "Đã hủy")
            {
                TempData["Error"] =
                    "Đơn hàng đã kết thúc, không thể thay đổi trạng thái.";

                return RedirectToAction(nameof(Details), new { id });
            }

            if (order.Status == status)
            {
                TempData["Error"] = "Đơn hàng đang ở trạng thái này.";
                return RedirectToAction(nameof(Details), new { id });
            }

            // KIỂM TRA QUY TRÌNH CHUYỂN TRẠNG THÁI
            bool validTransition = status switch
            {
                "Đã xác nhận" =>
                    order.Status == "Chờ xác nhận",

                "Đang giao hàng" =>
                    order.Status == "Đã xác nhận",

                "Đã giao hàng" =>
                    order.Status == "Đang giao hàng",

                "Đã hủy" =>
                    order.Status == "Chờ xác nhận" ||
                    order.Status == "Đã xác nhận" ||
                    order.Status == "Đang giao hàng",

                _ => false
            };

            if (!validTransition)
            {
                TempData["Error"] =
                    "Không thể chuyển đơn hàng sang trạng thái này.";

                return RedirectToAction(nameof(Details), new { id });
            }

            var now = DateTime.UtcNow;

            var history = new OrderStatusHistory
            {
                Status = status,
                Note = string.IsNullOrWhiteSpace(note)
                    ? $"Đơn hàng được cập nhật thành: {status}"
                    : note.Trim(),
                UpdatedBy = User.Identity?.Name ?? "Admin",
                UpdatedAt = now
            };

            // CẬP NHẬT MONGODB
            var update = Builders<Order>.Update
                .Set(x => x.Status, status)
                .Set(x => x.UpdatedAt, now)
                .Push(x => x.StatusHistory, history);

            // Chỉ cập nhật nếu trạng thái chưa bị thay đổi ở phiên khác
            var result = await _orders.UpdateOneAsync(
                x => x.Id == id && x.Status == order.Status,
                update
            );

            if (result.ModifiedCount == 0)
            {
                TempData["Error"] =
                    "Đơn hàng đã được cập nhật ở một phiên khác. Vui lòng tải lại.";

                return RedirectToAction(nameof(Details), new { id });
            }

            // CẬP NHẬT ĐỐI TƯỢNG ĐỂ GỬI THÔNG BÁO
            order.Status = status;
            order.UpdatedAt = now;

            // GỬI THÔNG BÁO CHO KHÁCH HÀNG
            try
            {
                await _notificationService
                    .CreateOrderStatusNotificationAsync(order);

                TempData["Success"] =
                    "Cập nhật trạng thái đơn hàng và gửi thông báo thành công.";
            }
            catch (Exception)
            {
                // Đơn hàng đã được cập nhật trong MongoDB.
                // Lỗi thông báo không làm mất dữ liệu đơn hàng.
                TempData["Success"] =
                    "Đã cập nhật đơn hàng nhưng chưa gửi được thông báo.";
            }

            return RedirectToAction(nameof(Details), new { id });
        }
    }
}
