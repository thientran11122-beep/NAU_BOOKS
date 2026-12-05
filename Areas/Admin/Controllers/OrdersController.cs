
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
        private readonly VoucherService _voucherService;
        private readonly CustomerVoucherService _customerVoucherService;
        private readonly MembershipService _membershipService;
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
            MongoDbService mongoDbService,
            NotificationService notificationService,
            VoucherService voucherService,
            CustomerVoucherService customerVoucherService,
            MembershipService membershipService,
            ILogger<OrdersController> logger)
        {
            _orders = mongoDbService.Database
                .GetCollection<Order>("orders");

            _notificationService = notificationService;
            _voucherService = voucherService;
            _customerVoucherService = customerVoucherService;
            _membershipService = membershipService;
            _logger = logger;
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

            if (status == "Đã hủy" &&
                order.PaymentStatus == PaymentStatuses.Paid)
            {
                TempData["Error"] =
                    "Đơn đã thanh toán; cần xử lý hoàn tiền trước khi hủy đơn.";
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
            var updates = new List<UpdateDefinition<Order>>
            {
                Builders<Order>.Update
                .Set(x => x.Status, status)
                .Set(x => x.UpdatedAt, now)
                .Push(x => x.StatusHistory, history)
            };
            var markOnlinePaymentFailed =
                status == "Đã hủy" &&
                order.PaymentMethod != PaymentMethods.CashOnDelivery &&
                order.PaymentStatus != PaymentStatuses.Paid;
            if (markOnlinePaymentFailed)
            {
                updates.Add(Builders<Order>.Update
                    .Set(x => x.PaymentStatus, PaymentStatuses.Failed)
                    .Push(x => x.PaymentHistory, new PaymentStatusHistoryEntry
                    {
                        Status = PaymentStatuses.Failed,
                        ChangedAtUtc = now,
                        ChangedBy = User.Identity?.Name ?? "Admin",
                        Note = "Đơn hàng bị hủy trước khi thanh toán trực tuyến được xác nhận."
                    }));
            }
            var update = Builders<Order>.Update.Combine(updates);

            // Chỉ cập nhật nếu trạng thái chưa bị thay đổi ở phiên khác
            var statusFilter = Builders<Order>.Filter.And(
                Builders<Order>.Filter.Eq(x => x.Id, id),
                Builders<Order>.Filter.Eq(x => x.Status, order.Status));
            if (status == "Đã hủy")
            {
                statusFilter &= Builders<Order>.Filter.Ne(
                    x => x.PaymentStatus,
                    PaymentStatuses.Paid);
            }
            var result = await _orders.UpdateOneAsync(
                statusFilter,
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
            var membershipSyncSucceeded = true;
            if ((status is "Đã giao hàng" or "Đã hủy") &&
                ObjectId.TryParse(order.OwnerId, out _))
            {
                try
                {
                    await _membershipService.RecalculateUserAsync(
                        order.OwnerId,
                        status == "Đã giao hàng"
                            ? "Đơn hàng giao thành công"
                            : "Đơn hàng bị hủy",
                        order.Id,
                        invalidatedOrder: status == "Đã hủy");
                }
                catch (Exception membershipException)
                {
                    membershipSyncSucceeded = false;
                    _logger.LogError(
                        membershipException,
                        "Đơn hàng {OrderCode} đã cập nhật nhưng không thể đồng bộ hạng thành viên {UserId}.",
                        order.OrderCode,
                        order.OwnerId);
                }
            }

            var voucherReleaseFailed = false;
            if (status == "Đã hủy" && !string.IsNullOrWhiteSpace(order.VoucherId))
            {
                try
                {
                    if (!await _voucherService.ReleaseRedemptionAsync(
                            order.VoucherId,
                            order.Id!))
                    {
                        voucherReleaseFailed = true;
                        _logger.LogError(
                            "Không thể hoàn lượt voucher cho đơn hàng {OrderCode}, voucher {VoucherId}.",
                            order.OrderCode,
                            order.VoucherId);
                    }
                    else
                    {
                        try
                        {
                            await _customerVoucherService.MarkUnredeemedAsync(
                                order.OwnerId,
                                order.VoucherId,
                                order.CreatedAt);
                        }
                        catch (Exception walletException)
                        {
                            _logger.LogError(
                                walletException,
                                "Đã hoàn lượt voucher cho đơn hàng {OrderCode} nhưng không thể cập nhật ví của {UserId}.",
                                order.OrderCode,
                                order.OwnerId);
                        }
                    }
                }
                catch (Exception voucherException)
                {
                    voucherReleaseFailed = true;
                    _logger.LogError(
                        voucherException,
                        "Không thể hoàn lượt voucher cho đơn hàng {OrderCode}, voucher {VoucherId}.",
                        order.OrderCode,
                        order.VoucherId);
                }
            }

            // GỬI THÔNG BÁO CHO KHÁCH HÀNG
            var notificationSent = true;
            try
            {
                await _notificationService
                    .CreateOrderStatusNotificationAsync(order);
            }
            catch (Exception)
            {
                // Đơn hàng đã được cập nhật trong MongoDB.
                // Lỗi thông báo không làm mất dữ liệu đơn hàng.
                notificationSent = false;
            }

            if (voucherReleaseFailed)
            {
                TempData["Error"] =
                    "Đơn hàng đã hủy nhưng chưa thể hoàn lượt voucher. Vui lòng kiểm tra lại.";
            }
            else
            {
                TempData["Success"] = notificationSent
                    ? "Cập nhật trạng thái đơn hàng và gửi thông báo thành công."
                    : "Đã cập nhật đơn hàng nhưng chưa gửi được thông báo.";
            }
            if (!membershipSyncSucceeded)
            {
                TempData["Warning"] =
                    "Đơn hàng đã cập nhật nhưng chưa đồng bộ hạng thành viên. Hãy chạy Đồng bộ hạng trong Admin Membership.";
            }

            return RedirectToAction(nameof(Details), new { id });
        }
    }
}
