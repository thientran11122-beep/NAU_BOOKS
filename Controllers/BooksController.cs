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
        private readonly BestSellerService _bestSellerService;
        private readonly BookReviewService _bookReviewService;
        private readonly ILogger<BooksController> _logger;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public BooksController(
            BookService bookService,
            CategoryService categoryService,
            BestSellerService bestSellerService,
            BookReviewService bookReviewService,
            ILogger<BooksController> logger,
            IStringLocalizer<SharedResource> localizer)
        {
            _bookService = bookService;
            _categoryService = categoryService;
            _bestSellerService = bestSellerService;
            _bookReviewService = bookReviewService;
            _logger = logger;
            _localizer = localizer;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? keyword, string? categoryId, int page = 1)
        {
            keyword = keyword?.Trim();
            if (keyword?.Length > 100 || keyword?.Any(char.IsControl) == true)
                return BadRequest(_localizer["SmartSearch.InvalidQuery"].Value);

            page = Math.Clamp(page, 1, 100000);
            var model = new BookCatalogViewModel
            {
                Keyword = keyword,
                CategoryId = categoryId,
                Page = page,
                PageSize = PageSize
            };

            try
            {
                var categories = await _categoryService.GetActiveAsync();
                if (!string.IsNullOrWhiteSpace(model.Keyword))
                {
                    var matchingCategories = await _categoryService.SearchActiveAsync(
                        model.Keyword,
                        100);
                    var searchResult = await _bookService.SearchCatalogAsync(
                        model.Keyword,
                        categoryId,
                        matchingCategories
                            .Select(category => category.Id)
                            .OfType<string>()
                            .ToList(),
                        model.Page,
                        PageSize);

                    PopulateCategoryNames(searchResult.Books, categories);
                    model.Books = searchResult.Books;
                    model.Page = searchResult.Page;
                    model.TotalItems = (int)Math.Min(searchResult.TotalCount, int.MaxValue);
                }
                else
                {
                    var books = await _bookService.GetActiveAsync();
                    PopulateCategoryNames(books, categories);

                    if (!string.IsNullOrWhiteSpace(categoryId))
                        books = books.Where(book => book.Category == categoryId).ToList();

                    model.TotalItems = books.Count;
                    model.Books = books
                        .Skip((model.Page - 1) * PageSize)
                        .Take(PageSize)
                        .ToList();
                }

                model.Categories = categories;
                model.TotalPages = (int)Math.Ceiling(model.TotalItems / (double)PageSize);
                if (model.TotalPages > 0 && model.Page > model.TotalPages)
                    model.Page = model.TotalPages;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể tải danh sách sách phía khách hàng.");
                ViewData["CatalogError"] = _localizer["Books.CatalogError"].Value;
            }

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Categories()
        {
            try
            {
                return View(await _categoryService.GetActiveAsync());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể tải danh sách danh mục sách.");
                Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                ViewData["CatalogError"] = _localizer["Books.CatalogError"].Value;
                return View(new List<Category>());
            }
        }

        [HttpGet]
        public async Task<IActionResult> NewArrivals(int page = 1)
        {
            page = Math.Clamp(page, 1, 100000);
            var model = new BookCatalogViewModel
            {
                PageTitle = _localizer["Sidebar.NewBooks"].Value,
                Page = page,
                PageSize = PageSize
            };

            try
            {
                var result = await _bookService.GetNewArrivalsPageAsync(page, PageSize);
                var categories = await _categoryService.GetActiveAsync();
                PopulateCategoryNames(result.Books, categories);

                model.Books = result.Books;
                model.Page = result.Page;
                model.Categories = categories;
                model.TotalItems = (int)Math.Min(result.TotalCount, int.MaxValue);
                model.TotalPages = (int)Math.Ceiling(
                    result.TotalCount / (double)PageSize);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể tải trang sách mới phát hành.");
                Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                ViewData["CatalogError"] = _localizer["Books.CatalogError"].Value;
            }

            return View("Collection", model);
        }

        [HttpGet]
        public async Task<IActionResult> BestSellers(int page = 1)
        {
            page = Math.Clamp(page, 1, 100000);
            var model = new BookCatalogViewModel
            {
                PageTitle = _localizer["Sidebar.BestSellers"].Value,
                Page = page,
                PageSize = PageSize
            };

            try
            {
                var result = await _bestSellerService.GetPublicPageAsync(page, PageSize);
                var categories = await _categoryService.GetActiveAsync();
                var books = result.Books
                    .Select(item => item.Book)
                    .ToList();
                PopulateCategoryNames(books, categories);

                model.Books = books;
                model.Categories = categories;
                model.Page = result.Page;
                model.TotalItems = result.TotalCount;
                model.TotalPages = (int)Math.Ceiling(
                    result.TotalCount / (double)PageSize);
                model.DeliveredSalesByBook = result.Books
                    .Where(item => !string.IsNullOrWhiteSpace(item.Book.Id))
                    .ToDictionary(
                        item => item.Book.Id!,
                        item => item.SoldCount,
                        StringComparer.Ordinal);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể tải trang sách bán chạy.");
                Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                ViewData["CatalogError"] = _localizer["Books.CatalogError"].Value;
            }

            return View("Collection", model);
        }

        [HttpGet]
        [ResponseCache(
            NoStore = true,
            Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Suggestions(string? q)
        {
            var keyword = q?.Trim() ?? string.Empty;
            if (keyword.Length > 100 || keyword.Any(char.IsControl))
            {
                return BadRequest(new
                {
                    error = _localizer["SmartSearch.InvalidQuery"].Value
                });
            }

            try
            {
                var hotCategories = await _categoryService.GetSuggestionCategoriesAsync();
                var matchingCategories = string.IsNullOrWhiteSpace(keyword)
                    ? hotCategories
                    : await _categoryService.SearchActiveAsync(keyword, 100);

                List<Book> books;
                List<Book> popularBooks = new();
                List<Book> newBooks = new();
                long totalResults = 0;

                if (string.IsNullOrWhiteSpace(keyword))
                {
                    popularBooks = (await _bookService.GetBestSellersAsync(4))
                        .Where(IsSuggestionBook)
                        .ToList();
                    newBooks = (await _bookService.GetNewArrivalsAsync(4))
                        .Where(IsSuggestionBook)
                        .ToList();
                    books = new List<Book>();
                }
                else
                {
                    var searchResult = await _bookService.SearchCatalogAsync(
                        keyword,
                        categoryId: null,
                        matchingCategoryIds: matchingCategories
                            .Select(category => category.Id)
                            .OfType<string>()
                            .ToList(),
                        page: 1,
                        pageSize: 8);
                    books = searchResult.Books;
                    totalResults = searchResult.TotalCount;
                }

                return Json(new
                {
                    books = books.Select(CreateBookSuggestion),
                    categories = matchingCategories
                        .Take(6)
                        .Select(category => new
                        {
                            name = category.Name,
                            url = Url.Action(
                                nameof(Index),
                                "Books",
                                new { categoryId = category.Id })
                        }),
                    hotKeywords = hotCategories.Select(category => new
                    {
                        text = category.Name,
                        url = Url.Action(
                            nameof(Index),
                            "Books",
                            new { keyword = category.Name })
                    }),
                    popularBooks = popularBooks.Select(CreateBookSuggestion),
                    newBooks = newBooks.Select(CreateBookSuggestion),
                    totalResults
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể tải gợi ý tìm kiếm sách.");
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { error = _localizer["SmartSearch.RequestError"].Value });
            }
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

        private object CreateBookSuggestion(Book book) => new
        {
            id = book.Id,
            title = book.Title,
            author = book.Author,
            imageUrl = string.IsNullOrWhiteSpace(book.ImageUrl)
                ? Url.Content("~/assets/naubooks-logo.png")
                : book.ImageUrl,
            price = book.Price,
            originalPrice = book.OriginalPrice,
            url = Url.Action(nameof(Details), "Books", new { id = book.Id })
        };

        private static bool IsSuggestionBook(Book book) =>
            book.IsActive &&
            !string.IsNullOrWhiteSpace(book.Id) &&
            !string.IsNullOrWhiteSpace(book.Title) &&
            book.Price > 0;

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
