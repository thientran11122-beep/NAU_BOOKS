
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using NAU_BOOKS.Web;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers
{
    public class CartController : Controller
    {
        private readonly CartService _cartService;
        private readonly BookService _bookService;
        private readonly FlashSaleService _flashSaleService;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public CartController(
            CartService cartService,
            BookService bookService,
            FlashSaleService flashSaleService,
            IStringLocalizer<SharedResource> localizer)
        {
            _cartService = cartService;
            _bookService = bookService;
            _flashSaleService = flashSaleService;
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
        public async Task<IActionResult> Index()
        {
            if (User.Identity?.IsAuthenticated != true)
                return RequireLogin("/Cart");

            var userId = GetUserId();

            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var cart = await _cartService.GetCartAsync(userId);

            var model = new CartViewModel();

            foreach (var item in cart.Items)
            {
                var book = await _bookService.GetByIdAsync(item.BookId);

                // Bỏ qua sách không còn tồn tại hoặc đã ngừng kinh doanh
                if (book == null || !book.IsActive)
                    continue;

                var offer = await _flashSaleService.GetActiveOfferForBookAsync(
                    book.Id!,
                    book.Price,
                    DateTime.UtcNow);

                model.Items.Add(new CartLineViewModel
                {
                    BookId = book.Id!,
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

            return View(model);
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
                    ? _localizer["Cart.Success.Removed"]
                    : _localizer["Cart.Error.RemoveFailed"];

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

            TempData["CartSuccess"] = _localizer["Cart.Success.Cleared"];

            return RedirectToAction(nameof(Index));
        }
    }
}
