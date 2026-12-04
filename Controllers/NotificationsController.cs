
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Controllers
{
    [Authorize]
    public class NotificationsController : Controller
    {
        private readonly NotificationService _notificationService;

        public NotificationsController(
            NotificationService notificationService)
        {
            _notificationService = notificationService;
        }

        private string? GetUserId()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier);
        }

        // Danh sách thông báo
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var userId = GetUserId();

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var notifications =
                await _notificationService.GetLatestAsync(userId, 50);

            ViewBag.UnreadCount =
                await _notificationService.GetUnreadCountAsync(userId);
            ViewBag.ActiveAccountSection = "Notifications";
            ViewBag.AccountName = User.Identity?.Name;

            return View(notifications);
        }

        // Đánh dấu một thông báo đã đọc
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAsRead(
            string id,
            string? returnUrl)
        {
            var userId = GetUserId();

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var notification = (await _notificationService
                .GetLatestAsync(userId, 100))
                .FirstOrDefault(x => x.Id == id);

            if (notification == null)
                return NotFound();

            await _notificationService.MarkAsReadAsync(userId, id);

            if (!string.IsNullOrWhiteSpace(notification.OrderId))
            {
                return RedirectToAction(
                    "Details",
                    "Orders",
                    new { id = notification.OrderId });
            }

            if (!string.IsNullOrWhiteSpace(returnUrl) &&
                Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }

            return RedirectToAction(nameof(Index));
        }

        // Đánh dấu tất cả đã đọc
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllAsRead()
        {
            var userId = GetUserId();

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            await _notificationService.MarkAllAsReadAsync(userId);

            TempData["Success"] = "Đã đánh dấu tất cả thông báo là đã đọc.";

            return RedirectToAction(nameof(Index));
        }
    }
}
