using System.Security.Claims;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using NAU_BOOKS.Web;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers
{
    public class BooksController : Controller
    {
        private const int PageSize = 12;
        private readonly BookService _bookService;
        private readonly CategoryService _categoryService;
        private readonly BookReviewService _bookReviewService;
        private readonly ILogger<BooksController> _logger;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public BooksController(
            BookService bookService,
            CategoryService categoryService,
            BookReviewService bookReviewService,
            ILogger<BooksController> logger,
            IStringLocalizer<SharedResource> localizer)
        {
            _bookService = bookService;
            _categoryService = categoryService;
            _bookReviewService = bookReviewService;
            _logger = logger;
            _localizer = localizer;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? keyword, string? categoryId, int page = 1)
        {
            page = Math.Max(1, page);
            var model = new BookCatalogViewModel
            {
                Keyword = keyword?.Trim(),
                CategoryId = categoryId,
                Page = page,
                PageSize = PageSize
            };

            try
            {
                var categories = await _categoryService.GetActiveAsync();
                var books = await _bookService.GetActiveAsync();
                PopulateCategoryNames(books, categories);

                if (!string.IsNullOrWhiteSpace(categoryId))
                    books = books.Where(book => book.Category == categoryId).ToList();

                if (!string.IsNullOrWhiteSpace(model.Keyword))
                {
                    books = books.Where(book =>
                        book.Title.Contains(model.Keyword, StringComparison.CurrentCultureIgnoreCase) ||
                        book.Author.Contains(model.Keyword, StringComparison.CurrentCultureIgnoreCase) ||
                        book.CategoryName.Contains(model.Keyword, StringComparison.CurrentCultureIgnoreCase))
                        .ToList();
                }

                model.Categories = categories;
                model.TotalItems = books.Count;
                model.TotalPages = (int)Math.Ceiling(model.TotalItems / (double)PageSize);
                if (model.TotalPages > 0 && model.Page > model.TotalPages)
                    model.Page = model.TotalPages;

                model.Books = books
                    .Skip((model.Page - 1) * PageSize)
                    .Take(PageSize)
                    .ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể tải danh sách sách phía khách hàng.");
                ViewData["CatalogError"] = _localizer["Books.CatalogError"];
            }

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return BookNotFound();

            try
            {
                var book = await _bookService.GetByIdAsync(id);
                if (book == null || !book.IsActive)
                    return BookNotFound();

                var category = await _categoryService.GetByIdAsync(book.Category);
                book.CategoryName = category?.Name ?? "Danh mục sách";
                var model = await BuildDetailsViewModelAsync(book);
                return View(model);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể tải chi tiết sách {BookId}.", id);
                return StatusCode(503, _localizer["Books.DetailsError"].Value);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitReview(
            string id,
            BookReviewInputViewModel input)
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                var returnUrl = Url.Action(nameof(Details), new { id }) ?? "/Books";
                return RedirectToAction(
                    "Login",
                    "Account",
                    new { returnUrl });
            }

            if (!User.IsInRole("Customer"))
                return Forbid();

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Challenge();

            var book = await _bookService.GetByIdAsync(id);
            if (book == null || !book.IsActive)
                return BookNotFound();

            var category = await _categoryService.GetByIdAsync(book.Category);
            book.CategoryName = category?.Name ?? "Danh mục sách";

            if (!ModelState.IsValid)
            {
                var invalidModel = await BuildDetailsViewModelAsync(book, input);
                return View("Details", invalidModel);
            }

            try
            {
                var result = await _bookReviewService.SubmitAsync(
                    book.Id!,
                    userId,
                    User.Identity?.Name ?? string.Empty,
                    input.Rating,
                    input.Comment);

                if (!result.Success)
                {
                    ModelState.AddModelError(string.Empty, result.Message);
                    var invalidModel = await BuildDetailsViewModelAsync(book, input);
                    return View("Details", invalidModel);
                }

                TempData["BookReviewSuccess"] = result.Message;
                return RedirectToAction(nameof(Details), new { id = book.Id });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Không thể lưu đánh giá sách {BookId} của khách hàng {UserId}.",
                    book.Id,
                    userId);
                return StatusCode(
                    503,
                    _localizer["BookDetails.ReviewSaveError"].Value);
            }
        }

        private async Task<BookDetailsViewModel> BuildDetailsViewModelAsync(
            Book book,
            BookReviewInputViewModel? input = null)
        {
            var relatedBooks = string.IsNullOrWhiteSpace(book.Id)
                ? new List<Book>()
                : await _bookService.GetRelatedAsync(
                    book.Category,
                    book.Id,
                    4);
            foreach (var relatedBook in relatedBooks)
                relatedBook.CategoryName = book.CategoryName;

            var reviews = await _bookReviewService.GetForBookAsync(book.Id ?? string.Empty);
            reviews = reviews
                .Where(review => review.Rating is >= 1 and <= 5)
                .ToList();

            var model = new BookDetailsViewModel
            {
                Book = book,
                DescriptionParagraphs = FormatDescription(book.Description),
                RelatedBooks = relatedBooks,
                Reviews = reviews,
                ImageUrls = string.IsNullOrWhiteSpace(book.ImageUrl)
                    ? new List<string>()
                    : new List<string> { book.ImageUrl },
                RatingCounts = Enumerable.Range(1, 5)
                    .ToDictionary(
                        rating => rating,
                        rating => reviews.Count(review => review.Rating == rating)),
                AverageRating = reviews.Count == 0
                    ? 0
                    : (decimal)reviews.Average(review => review.Rating)
            };

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (User.IsInRole("Customer") &&
                !string.IsNullOrWhiteSpace(userId))
            {
                var existingReview = await _bookReviewService.GetForCustomerAsync(
                    book.Id ?? string.Empty,
                    userId);
                model.HasReviewed = existingReview != null;
                model.CanReview = await _bookReviewService.HasVerifiedPurchaseAsync(
                    book.Id ?? string.Empty,
                    userId);
                model.ReviewEligibilityMessage = model.CanReview
                    ? string.Empty
                    : "Chỉ khách hàng đã nhận sách trong đơn hàng đã giao mới có thể đánh giá.";
                model.ReviewInput = input ?? new BookReviewInputViewModel
                {
                    Rating = existingReview?.Rating ?? 5,
                    Comment = existingReview?.Comment ?? string.Empty
                };
            }
            else
            {
                model.ReviewEligibilityMessage =
                    "Đăng nhập bằng tài khoản khách hàng đã nhận sách để gửi đánh giá.";
                model.ReviewInput = input ?? new BookReviewInputViewModel();
            }

            return model;
        }

        private static List<string> FormatDescription(string? description)
        {
            if (string.IsNullOrWhiteSpace(description))
                return new List<string>();

            var text = WebUtility.HtmlDecode(description)
                .Replace('\u00a0', ' ');
            text = Regex.Replace(
                text,
                @"(?is)<(script|style)\b[^>]*>.*?</\1\s*>",
                " ");
            text = Regex.Replace(
                text,
                @"(?i)<\s*br\b[^>]*>|</\s*(?:p|div|li|h[1-6]|section|article|blockquote|tr)\s*>",
                "\n");
            text = Regex.Replace(
                text,
                @"(?i)<\s*li\b[^>]*>",
                "\n- ");
            text = Regex.Replace(text, @"(?s)<!--.*?-->", " ");
            text = Regex.Replace(
                text,
                @"</?[A-Za-z][A-Za-z0-9:-]*(?:\s+[^<>]*)?\s*/?>",
                " ");

            return text
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => Regex.Replace(line, @"\s+", " ").Trim())
                .Where(line => line.Length > 0)
                .ToList();
        }

        private IActionResult BookNotFound()
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("NotFound");
        }

        private static void PopulateCategoryNames(
            IEnumerable<Book> books,
            IEnumerable<Category> categories)
        {
            var categoryNames = categories
                .Where(category => !string.IsNullOrWhiteSpace(category.Id))
                .ToDictionary(category => category.Id!, category => category.Name);

            foreach (var book in books)
            {
                book.CategoryName = categoryNames.TryGetValue(book.Category, out var name)
                    ? name
                    : "Danh mục sách";
            }
        }
    }
}
