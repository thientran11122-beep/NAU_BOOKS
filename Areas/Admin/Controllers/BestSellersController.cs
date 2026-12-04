using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public sealed class BestSellersController : Controller
{
    private const int CandidateLimit = 50;
    private const int FeaturedBookLimit = 100;
    private readonly BestSellerService _bestSellerService;
    private readonly BookService _bookService;
    private readonly CategoryService _categoryService;

    public BestSellersController(
        BestSellerService bestSellerService,
        BookService bookService,
        CategoryService categoryService)
    {
        _bestSellerService = bestSellerService;
        _bookService = bookService;
        _categoryService = categoryService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? categoryId, string? keyword)
    {
        return View(await BuildPageAsync(categoryId, keyword));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveConfiguration(
        BestSellerConfigurationInputModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Số lượng hiển thị hoặc thứ tự ưu tiên không hợp lệ.";
            return RedirectToAction(
                nameof(Index),
                new { categoryId = model.CategoryId, keyword = model.Keyword });
        }

        var selectedBooks = model.FeaturedBooks
            .Where(item => item.IsFeatured)
            .ToList();
        if (selectedBooks.Count > FeaturedBookLimit ||
            selectedBooks.Select(item => item.BookId)
                .Distinct(StringComparer.Ordinal)
                .Count() != selectedBooks.Count ||
            selectedBooks.Any(item => !ObjectId.TryParse(item.BookId, out _)))
        {
            TempData["Error"] = "Danh sách sách ưu tiên không hợp lệ.";
            return RedirectToAction(
                nameof(Index),
                new { categoryId = model.CategoryId, keyword = model.Keyword });
        }

        var selectedBooksFromCatalog = await _bookService.GetByIdsAsync(
            selectedBooks.Select(item => item.BookId));
        var activeBookIds = selectedBooksFromCatalog
            .Where(book => book.IsActive && !string.IsNullOrWhiteSpace(book.Id))
            .Select(book => book.Id!)
            .ToHashSet(StringComparer.Ordinal);
        if (selectedBooks.Any(item => !activeBookIds.Contains(item.BookId)))
        {
            TempData["Error"] =
                "Chỉ có thể ưu tiên sách còn tồn tại và đang kinh doanh.";
            return RedirectToAction(
                nameof(Index),
                new { categoryId = model.CategoryId, keyword = model.Keyword });
        }

        var preferences = selectedBooks
            .Select(item => new BestSellerBookPreference
            {
                BookId = item.BookId,
                SortOrder = item.SortOrder
            })
            .ToList();
        if (!await _bestSellerService.SaveSettingsAsync(
                model.ProductDisplayLimit,
                preferences))
        {
            TempData["Error"] = "Không thể lưu cấu hình sách bán chạy.";
            return RedirectToAction(
                nameof(Index),
                new { categoryId = model.CategoryId, keyword = model.Keyword });
        }

        TempData["Success"] = "Đã lưu cấu hình Sách bán chạy.";
        return RedirectToAction(
            nameof(Index),
            new { categoryId = model.CategoryId, keyword = model.Keyword });
    }

    private async Task<BestSellerAdminPageViewModel> BuildPageAsync(
        string? categoryId,
        string? keyword)
    {
        var categories = await _categoryService.GetActiveAsync();
        var selectedCategoryId = ObjectId.TryParse(categoryId, out _) &&
                                 categories.Any(category =>
                                     string.Equals(
                                         category.Id,
                                         categoryId,
                                         StringComparison.Ordinal))
            ? categoryId
            : null;
        var settings = await _bestSellerService.GetSettingsAsync();
        var preferences = settings.FeaturedBooks ?? new List<BestSellerBookPreference>();
        var configuredIds = preferences
            .Where(item => ObjectId.TryParse(item.BookId, out _))
            .Select(item => item.BookId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var configuredBooks = await _bookService.GetByIdsAsync(configuredIds);
        var configuredBookIds = configuredIds.ToHashSet(StringComparer.Ordinal);

        var activeBooks = await _bookService.GetActiveAsync();
        var matchingBooks = activeBooks
            .Where(book =>
                (selectedCategoryId == null ||
                 string.Equals(
                     book.Category,
                     selectedCategoryId,
                     StringComparison.Ordinal)) &&
                MatchesKeyword(book, keyword))
            .OrderBy(book => book.Title, StringComparer.CurrentCultureIgnoreCase)
            .Take(CandidateLimit)
            .ToList();

        var candidateBooks = configuredBooks
            .Concat(matchingBooks)
            .Where(book => !string.IsNullOrWhiteSpace(book.Id))
            .GroupBy(book => book.Id!, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
        var preferenceByBookId = preferences
            .Where(item => ObjectId.TryParse(item.BookId, out _))
            .GroupBy(item => item.BookId, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(item => item.SortOrder).First(),
                StringComparer.Ordinal);
        var featureCandidates = candidateBooks
            .Select(book =>
            {
                var isFeatured = preferenceByBookId.TryGetValue(
                    book.Id!,
                    out var preference);
                return new BestSellerCandidateViewModel
                {
                    Book = book,
                    IsFeatured = isFeatured,
                    SortOrder = isFeatured ? preference!.SortOrder : 0
                };
            })
            .OrderByDescending(candidate => candidate.IsFeatured)
            .ThenBy(candidate => candidate.SortOrder)
            .ThenBy(
                candidate => candidate.Book.Title,
                StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var rankings = await _bestSellerService.GetAdminRankingsAsync(
            selectedCategoryId);
        var categoryNames = categories
            .Where(category => !string.IsNullOrWhiteSpace(category.Id))
            .ToDictionary(
                category => category.Id!,
                category => category.Name,
                StringComparer.Ordinal);
        foreach (var ranking in rankings)
        {
            ranking.Book.CategoryName = categoryNames.TryGetValue(
                ranking.Book.Category,
                out var categoryName)
                ? categoryName
                : string.Empty;
        }

        return new BestSellerAdminPageViewModel
        {
            Categories = categories,
            Rankings = rankings,
            FeatureCandidates = featureCandidates,
            CategoryId = selectedCategoryId,
            Keyword = keyword,
            ProductDisplayLimit = settings.ProductDisplayLimit,
            FeaturedBookCount = preferences.Count,
            HasCompletedSales = rankings.Count > 0
        };
    }

    private static bool MatchesKeyword(Book book, string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return true;

        var normalizedKeyword = keyword.Trim();
        return book.Title.Contains(
                   normalizedKeyword,
                   StringComparison.CurrentCultureIgnoreCase) ||
               book.Author.Contains(
                   normalizedKeyword,
                   StringComparison.CurrentCultureIgnoreCase) ||
               book.ISBN.Contains(
                   normalizedKeyword,
                   StringComparison.CurrentCultureIgnoreCase);
    }
}
