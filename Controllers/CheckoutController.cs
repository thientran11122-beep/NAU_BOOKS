
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using NAU_BOOKS.Web;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers
{
    public class CheckoutController : Controller
    {
        private readonly OrderService _orderService;
        private readonly CartService _cartService;
        private readonly BookService _bookService;
        private readonly FlashSaleService _flashSaleService;
        private readonly VoucherService _voucherService;
        private readonly SiteSettingsService _siteSettingsService;
        private readonly VietQrPaymentService _vietQrPaymentService;
        private readonly OrderPaymentService _orderPaymentService;
        private readonly ZaloPayPaymentService _zaloPayPaymentService;
        private readonly MoMoPaymentService _moMoPaymentService;
        private readonly ILogger<CheckoutController> _logger;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public CheckoutController(
            OrderService orderService,
            CartService cartService,
            BookService bookService,
            FlashSaleService flashSaleService,
            VoucherService voucherService,
            SiteSettingsService siteSettingsService,
            VietQrPaymentService vietQrPaymentService,
            OrderPaymentService orderPaymentService,
            ZaloPayPaymentService zaloPayPaymentService,
            MoMoPaymentService moMoPaymentService,
            ILogger<CheckoutController> logger,
            IStringLocalizer<SharedResource> localizer)
        {
            _orderService = orderService;
            _cartService = cartService;
            _bookService = bookService;
            _flashSaleService = flashSaleService;
            _voucherService = voucherService;
            _siteSettingsService = siteSettingsService;
            _vietQrPaymentService = vietQrPaymentService;
            _orderPaymentService = orderPaymentService;
            _zaloPayPaymentService = zaloPayPaymentService;
            _moMoPaymentService = moMoPaymentService;
            _logger = logger;
            _localizer = localizer;
        }

        private string? CurrentUserId =>
            User.FindFirstValue(ClaimTypes.NameIdentifier);

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                return RedirectToAction(
                    "Login",
                    "Account",
                    new { returnUrl = "/Checkout" }
                );
            }

            var userId = CurrentUserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var cart = await _cartService.GetCartAsync(userId);

            if (cart.Items == null || cart.Items.Count == 0)
            {
                TempData["CartError"] = _localizer["Cart.Error.Empty"].Value;
                return RedirectToAction("Index", "Cart");
            }

            var model = new CheckoutViewModel
            {
                CustomerName = User.Identity?.Name ?? string.Empty
            };

            foreach (var item in cart.Items)
            {
                var book = await _bookService.GetByIdAsync(item.BookId);

                if (book == null || !book.IsActive)
                    continue;

                model.Items.Add(await CreateCartLineAsync(book, item.Quantity));
            }

            if (model.Items.Count == 0)
            {
                TempData["CartError"] = _localizer["Cart.Error.NoLongerAvailable"].Value;
                return RedirectToAction("Index", "Cart");
            }

            await PopulateVoucherSummaryAsync(
                model,
                cart.AppliedVoucherCode,
                userId,
                useAvailablePaymentDefault: true);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(CheckoutViewModel model)
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                return RedirectToAction(
                    "Login",
                    "Account",
                    new { returnUrl = "/Checkout" }
                );
            }

            var userId = CurrentUserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            // Nạp lại dữ liệu giỏ hàng để hiển thị nếu dữ liệu nhập sai.
            var cart = await _cartService.GetCartAsync(userId);
            model.Items.Clear();

            foreach (var item in cart.Items)
            {
                var book = await _bookService.GetByIdAsync(item.BookId);

                if (book == null || !book.IsActive)
                    continue;

                model.Items.Add(await CreateCartLineAsync(book, item.Quantity));
            }

            await PopulateVoucherSummaryAsync(
                model,
                cart.AppliedVoucherCode,
                userId);

            if (!ModelState.IsValid)
                return View(model);

            var result = await _orderService.CreateOrderAsync(userId, model);

            if (!result.Success || result.Data == null)
            {
                ModelState.AddModelError(string.Empty, result.Message);
                return View(model);
            }

            TempData["OrderSuccess"] = result.Message;

            return RedirectToAction(
                nameof(Success),
                new { id = result.Data.Id }
            );
        }

        [HttpGet]
        public async Task<IActionResult> Success(string id)
        {
            if (User.Identity?.IsAuthenticated != true)
                return RedirectToAction("Login", "Account");

            var userId = CurrentUserId;

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var order = await _orderService.GetByIdAsync(id);

            if (order == null || order.UserId != userId)
                return NotFound();

            if (await _orderPaymentService.MarkExpiredIfDueAsync(id))
                order = await _orderService.GetByIdAsync(id) ?? order;

            return View(order);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RefreshPaymentStatus(
            string id,
            string? returnUrl)
        {
            var userId = CurrentUserId;
            if (User.Identity?.IsAuthenticated != true ||
                string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized();
            }

            var order = await _orderService.GetByIdAsync(id);
            if (order == null || order.OwnerId != userId)
                return NotFound();

            await _orderPaymentService.MarkExpiredIfDueAsync(id);
            order = await _orderService.GetByIdAsync(id) ?? order;

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return Json(new
                {
                    status = OrderPaymentService.GetEffectiveStatus(order),
                    paidAtUtc = order.PaymentDetails?.PaidAtUtc
                });
            }

            var destination = Url.IsLocalUrl(returnUrl)
                ? returnUrl!
                : Url.Action(nameof(Success), new { id })!;
            return LocalRedirect(destination);
        }

        [HttpGet]
        public async Task<IActionResult> DownloadQr(string id)
        {
            var userId = CurrentUserId;
            if (User.Identity?.IsAuthenticated != true ||
                string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            var order = await _orderService.GetByIdAsync(id);
            if (order == null || order.OwnerId != userId)
                return NotFound();

            var payment = order.PaymentDetails;
            if (payment?.Provider != "VietQR" ||
                OrderPaymentService.GetEffectiveStatus(order) !=
                NAU_BOOKS.Web.Models.PaymentStatuses.Pending)
            {
                return NotFound();
            }

            try
            {
                var image = await _vietQrPaymentService.DownloadQrImageAsync(payment);
                return File(image, "image/png", $"VietQR-{order.OrderCode}.png");
            }
            catch (Exception ex) when (
                ex is HttpRequestException ||
                ex is InvalidDataException ||
                ex is InvalidOperationException)
            {
                _logger.LogError(
                    ex,
                    "Không thể tải ảnh VietQR cho đơn hàng {OrderCode}.",
                    order.OrderCode);
                return Problem(
                    title: "Không thể tải mã QR",
                    detail: "Vui lòng thử lại sau hoặc sao chép thông tin chuyển khoản.");
            }
        }

        [HttpGet]
        public async Task<IActionResult> QrImage(string id)
        {
            var userId = CurrentUserId;
            if (User.Identity?.IsAuthenticated != true ||
                string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            var order = await _orderService.GetByIdAsync(id);
            if (order == null || order.OwnerId != userId)
                return NotFound();

            var payment = order.PaymentDetails;
            if (payment?.Provider != "VietQR" ||
                OrderPaymentService.GetEffectiveStatus(order) !=
                NAU_BOOKS.Web.Models.PaymentStatuses.Pending)
            {
                return NotFound();
            }

            try
            {
                var image = await _vietQrPaymentService.DownloadQrImageAsync(payment);
                return File(image, "image/png");
            }
            catch (Exception ex) when (
                ex is HttpRequestException ||
                ex is InvalidDataException ||
                ex is InvalidOperationException)
            {
                _logger.LogError(
                    ex,
                    "Không thể hiển thị ảnh VietQR cho đơn hàng {OrderCode}.",
                    order.OrderCode);
                return Problem(
                    title: "Không thể hiển thị mã QR",
                    detail: "Vui lòng thử lại sau hoặc sao chép thông tin chuyển khoản.");
            }
        }

        private async Task<CartLineViewModel> CreateCartLineAsync(
            Models.Book book,
            int quantity)
        {
            var offer = await _flashSaleService.GetActiveOfferForBookAsync(
                book.Id!,
                book.Price,
                DateTime.UtcNow);

            return new CartLineViewModel
            {
                BookId = book.Id!,
                CategoryId = book.Category,
                Title = book.Title,
                Author = book.Author,
                ImageUrl = book.ImageUrl,
                Price = offer?.FlashPrice ?? book.Price,
                OriginalPrice = offer != null ? book.Price : book.OriginalPrice,
                Stock = book.Stock,
                Quantity = quantity,
                IsFlashSale = offer != null,
                RemainingFlashSaleQuantity = offer?.RemainingQuantity
            };
        }

        private async Task PopulateVoucherSummaryAsync(
            CheckoutViewModel model,
            string? code,
            string userId,
            bool useAvailablePaymentDefault = false)
        {
            var settings = await _siteSettingsService.GetAsync();
            var cashOnDeliveryAvailable = settings?.CashOnDeliveryEnabled == true;
            var bankTransferAvailable = _vietQrPaymentService.IsConfigured(settings);
            var zaloPayAvailable = _zaloPayPaymentService.IsPersonalQrAvailable(settings);
            var moMoAvailable = _moMoPaymentService.IsPersonalQrAvailable(settings);
            ViewBag.CashOnDeliveryAvailable = cashOnDeliveryAvailable;
            ViewBag.BankTransferAvailable = bankTransferAvailable;
            ViewBag.ZaloPayAvailable = zaloPayAvailable;
            ViewBag.MoMoAvailable = moMoAvailable;
            if (useAvailablePaymentDefault)
            {
                model.PaymentMethod = cashOnDeliveryAvailable
                    ? NAU_BOOKS.Web.Models.PaymentMethods.CashOnDelivery
                    : bankTransferAvailable
                        ? NAU_BOOKS.Web.Models.PaymentMethods.BankTransfer
                        : moMoAvailable
                            ? NAU_BOOKS.Web.Models.PaymentMethods.MoMo
                            : zaloPayAvailable
                                ? NAU_BOOKS.Web.Models.PaymentMethods.ZaloPay
                                : string.Empty;
            }
            ViewBag.ZaloPayMessage = ViewBag.ZaloPayAvailable
                ? "Quét QR cá nhân và nhập đúng số tiền, mã đơn hàng."
                : _zaloPayPaymentService.AvailabilityMessage;
            ViewBag.MoMoMessage = ViewBag.MoMoAvailable
                ? "Quét QR cá nhân và nhập đúng số tiền, mã đơn hàng."
                : _moMoPaymentService.AvailabilityMessage;
            model.ShippingFee = Math.Max(0, settings?.ShippingFee ?? 0);
            model.VoucherCode = code;
            model.VoucherDiscount = 0;
            model.VoucherMessage = null;
            if (string.IsNullOrWhiteSpace(code))
                return;

            var result = await _voucherService.ValidateAsync(
                code,
                userId,
                model.Items.Select(item => new VoucherLineItem
                {
                    BookId = item.BookId,
                    CategoryId = item.CategoryId,
                    UnitPrice = item.Price,
                    Quantity = item.Quantity
                }).ToList());
            if (result.Success)
                model.VoucherDiscount = result.DiscountAmount;
            else
                model.VoucherMessage = result.Message;
        }
    }
}
