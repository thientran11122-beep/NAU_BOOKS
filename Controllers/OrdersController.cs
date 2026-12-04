
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Controllers
{
    [Authorize]
    public class OrdersController : Controller
    {
        private readonly OrderService _orderService;
        private readonly NotificationService _notificationService;
        private readonly ILogger<OrdersController> _logger;

        private static readonly string[] AllowedStatuses =
        {
            "Chờ xác nhận",
            "Đã xác nhận",
            "Đang giao hàng",
            "Đã giao hàng",
            "Đã hủy"
        };

        public OrdersController(
            OrderService orderService,
            NotificationService notificationService,
            ILogger<OrdersController> logger)
        {
            _orderService = orderService;
            _notificationService = notificationService;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? status)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var orders = await _orderService.GetByUserIdAsync(userId);
            if (!string.IsNullOrWhiteSpace(status) &&
                AllowedStatuses.Contains(status, StringComparer.Ordinal))
            {
                orders = orders
                    .Where(x => x.Status == status)
                    .ToList();
            }

            ViewBag.ActiveAccountSection = "Orders";
            ViewBag.AccountName = User.Identity?.Name;
            ViewBag.SelectedStatus = status;
            return View(orders);
        }

        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var order = await _orderService.GetByIdAsync(id);

            // Chỉ chủ sở hữu đơn hàng mới được xem.
            if (order == null || order.OwnerId != userId)
                return NotFound();

            ViewBag.ActiveAccountSection = "Orders";
            ViewBag.AccountName = User.Identity?.Name;
            return View(order);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(string id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var result = await _orderService.CancelByCustomerAsync(userId, id);
            if (!result.Success)
            {
                TempData["AccountError"] = result.Message;
                return RedirectToAction(nameof(Details), new { id });
            }

            TempData["AccountSuccess"] = result.Message;
            if (result.Data != null)
            {
                try
                {
                    await _notificationService.CreateOrderStatusNotificationAsync(
                        result.Data);
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Đơn {OrderCode} đã hủy nhưng không tạo được thông báo cho {UserId}.",
                        result.Data.OrderCode,
                        userId);
                }
            }

            return RedirectToAction(nameof(Details), new { id });
        }
    }
}
