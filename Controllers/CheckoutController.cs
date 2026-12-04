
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
        private readonly IStringLocalizer<SharedResource> _localizer;

        public CheckoutController(
            OrderService orderService,
            CartService cartService,
            BookService bookService,
            FlashSaleService flashSaleService,
            IStringLocalizer<SharedResource> localizer)
        {
            _orderService = orderService;
            _cartService = cartService;
            _bookService = bookService;
            _flashSaleService = flashSaleService;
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
                TempData["CartError"] = _localizer["Cart.Error.Empty"];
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
                TempData["CartError"] = _localizer["Cart.Error.NoLongerAvailable"];
                return RedirectToAction("Index", "Cart");
            }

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

            return View(order);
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
    }
}
