
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using NAU_BOOKS.Web;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Controllers
{
    public class CartController : Controller
    {
        private readonly CartService _cartService;
        private readonly BookService _bookService;
        private readonly FlashSaleService _flashSaleService;
        private readonly VoucherService _voucherService;
        private readonly SiteSettingsService _siteSettingsService;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public CartController(
            CartService cartService,
            BookService bookService,
            FlashSaleService flashSaleService,
            VoucherService voucherService,
            SiteSettingsService siteSettingsService,
            IStringLocalizer<SharedResource> localizer)
        {
            _cartService = cartService;
            _bookService = bookService;
            _flashSaleService = flashSaleService;
            _voucherService = voucherService;
            _siteSettingsService = siteSettingsService;
            _localizer = localizer;
        }

        // Lấy ID tài khoản đang đăng nhập
        private string? GetUserId()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier);
        }

        // Chuyển đến đăng nhập và ghi nhớ trang cần quay lại
        private IActionResult RequireLogin(string returnUrl)
        {
            return RedirectToAction(
                "Login",
                "Account",
                new { returnUrl }
            )!;
        }

        // 1. Xem giỏ hàng
        [HttpGet]
        public async Task<IActionResult> Index(string? voucherCode)
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                var returnUrl = string.IsNullOrWhiteSpace(voucherCode)
                    ? "/Cart"
                    : "/Cart?voucherCode=" + Uri.EscapeDataString(voucherCode);
                return RequireLogin(returnUrl);
            }

            var userId = GetUserId();

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var cart = await _cartService.GetCartAsync(userId);

            if (!string.IsNullOrWhiteSpace(voucherCode))
            {
                var lines = await BuildCartLinesAsync(cart);
                var validation = await _voucherService.ValidateAsync(
                    voucherCode,
                    userId,
                    ToVoucherLines(lines));
                if (validation.Success)
                {
                    await _cartService.SetAppliedVoucherCodeAsync(
                        userId,
                        validation.Voucher!.Code);
                    cart = await _cartService.GetCartAsync(userId);
                }
                else
                {
                    TempData["CartError"] = validation.Message;
                }
            }

            var model = new CartViewModel();
            model.Items = await BuildCartLinesAsync(cart);
            await PopulateVoucherSummaryAsync(model, cart.AppliedVoucherCode, userId);

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApplyVoucher(string code)
        {
            if (User.Identity?.IsAuthenticated != true)
                return Unauthorized();

            var userId = GetUserId();
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var cart = await _cartService.GetCartAsync(userId);
            var lines = await BuildCartLinesAsync(cart);
            var validation = await _voucherService.ValidateAsync(
                code,
                userId,
                ToVoucherLines(lines));

            if (validation.Success)
            {
                await _cartService.SetAppliedVoucherCodeAsync(
                    userId,
                    validation.Voucher!.Code);
                cart = await _cartService.GetCartAsync(userId);
            }

            var model = new CartViewModel
            {
                Items = lines,
                VoucherMessage = validation.Message
            };
            await PopulateVoucherSummaryAsync(model, cart.AppliedVoucherCode, userId);
            model.VoucherMessage = validation.Message;

            return Json(ToApplyResponse(
                model,
                validation.Success,
                validation.Message));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveVoucher()
        {
            if (User.Identity?.IsAuthenticated != true)
                return Unauthorized();

            var userId = GetUserId();
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            await _cartService.SetAppliedVoucherCodeAsync(userId, null);
            var cart = await _cartService.GetCartAsync(userId);
            var model = new CartViewModel
            {
                Items = await BuildCartLinesAsync(cart)
            };
            await PopulateVoucherSummaryAsync(model, null, userId);

            return Json(ToApplyResponse(model, true, "Đã xóa mã giảm giá."));
        }

        // 2. Thêm sách vào giỏ
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(
            string bookId,
            int quantity = 1)
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                var returnUrl = Url.Action(
                    "Details",
                    "Books",
                    new { id = bookId }
                ) ?? "/Books";

                return RequireLogin(returnUrl);
            }

            var userId = GetUserId();

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var result = await _cartService.AddItemAsync(
                userId,
                bookId,
                quantity
            );

            TempData[result.Success ? "CartSuccess" : "CartError"] =
                result.Message;

            if (result.Success)
                return RedirectToAction(nameof(Index));

            return RedirectToAction("Details", "Books", new { id = bookId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BuyNow(
            string bookId,
            int quantity = 1)
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                var returnUrl = Url.Action(
                    "Details",
                    "Books",
                    new { id = bookId }
                ) ?? "/Books";

                return RequireLogin(returnUrl);
            }

            var userId = GetUserId();
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var result = await _cartService.AddItemAsync(
                userId,
                bookId,
                quantity);
            TempData[result.Success ? "CartSuccess" : "CartError"] = result.Message;

            return result.Success
                ? RedirectToAction("Index", "Checkout")
                : RedirectToAction("Details", "Books", new { id = bookId });
        }

[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> Update(string bookId, int quantity)
{
    if (User.Identity?.IsAuthenticated != true)
    {
        return RedirectToAction("Login", "Account");
    }

    var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

    if (string.IsNullOrWhiteSpace(userId))
    {
        return Challenge();
    }

    var result = await _cartService.UpdateQuantityAsync(
        userId,
        bookId,
        quantity
    );

    TempData[result.Success ? "CartSuccess" : "CartError"] = result.Message;

    return RedirectToAction(nameof(Index));
}

        // 4. Xóa một sản phẩm
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove(string bookId)
        {
            if (User.Identity?.IsAuthenticated != true)
                return RequireLogin("/Cart");

            var userId = GetUserId();

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var success = await _cartService.RemoveItemAsync(
                userId,
                bookId
            );

            TempData[success ? "CartSuccess" : "CartError"] =
                success
                    ? _localizer["Cart.Success.Removed"].Value
                    : _localizer["Cart.Error.RemoveFailed"].Value;

            return RedirectToAction(nameof(Index));
        }

        // 5. Xóa toàn bộ giỏ hàng
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Clear()
        {
            if (User.Identity?.IsAuthenticated != true)
                return RequireLogin("/Cart");

            var userId = GetUserId();

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            await _cartService.ClearCartAsync(userId);

            TempData["CartSuccess"] = _localizer["Cart.Success.Cleared"].Value;

            return RedirectToAction(nameof(Index));
        }

        private async Task<List<CartLineViewModel>> BuildCartLinesAsync(Cart cart)
        {
            var lines = new List<CartLineViewModel>();
            foreach (var item in cart.Items ?? new List<CartItem>())
            {
                var book = await _bookService.GetByIdAsync(item.BookId);
                if (book == null || !book.IsActive)
                    continue;

                var offer = await _flashSaleService.GetActiveOfferForBookAsync(
                    book.Id!,
                    book.Price,
                    DateTime.UtcNow);
                lines.Add(new CartLineViewModel
                {
                    BookId = book.Id!,
                    CategoryId = book.Category,
                    Title = book.Title,
                    Author = book.Author,
                    ImageUrl = book.ImageUrl,
                    Price = offer?.FlashPrice ?? book.Price,
                    OriginalPrice = offer != null ? book.Price : book.OriginalPrice,
                    Stock = book.Stock,
                    Quantity = item.Quantity,
                    IsFlashSale = offer != null,
                    RemainingFlashSaleQuantity = offer?.RemainingQuantity
                });
            }

            return lines;
        }

        private async Task PopulateVoucherSummaryAsync(
            CartViewModel model,
            string? code,
            string userId)
        {
            var settings = await _siteSettingsService.GetAsync();
            model.ShippingFee = Math.Max(0, settings?.ShippingFee ?? 0);
            model.VoucherCode = code;
            model.VoucherDiscount = 0;
            if (string.IsNullOrWhiteSpace(code))
                return;

            var result = await _voucherService.ValidateAsync(
                code,
                userId,
                ToVoucherLines(model.Items));
            if (result.Success)
                model.VoucherDiscount = result.DiscountAmount;
            else
                model.VoucherMessage = result.Message;
        }

        private static List<VoucherLineItem> ToVoucherLines(
            IEnumerable<CartLineViewModel> items) =>
            items.Select(item => new VoucherLineItem
            {
                BookId = item.BookId,
                CategoryId = item.CategoryId,
                UnitPrice = item.Price,
                Quantity = item.Quantity
            }).ToList();

        private static VoucherApplyResponse ToApplyResponse(
            CartViewModel model,
            bool success,
            string message) =>
            new()
            {
                Success = success,
                Message = message,
                VoucherCode = model.VoucherCode,
                Subtotal = model.TotalPrice,
                ShippingFee = model.ShippingFee,
                Discount = model.VoucherDiscount,
                Total = model.FinalAmount
            };
    }
}
