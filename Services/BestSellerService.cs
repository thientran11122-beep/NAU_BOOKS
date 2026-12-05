using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Services;

public sealed class BestSellerService
{
    private const string SettingsId = "home";
    private const int DefaultProductDisplayLimit = 8;
    private readonly IMongoCollection<BestSellerSettings> _settings;
    private readonly OrderService _orderService;
    private readonly BookService _bookService;
    private readonly BookReviewService _bookReviewService;

    public BestSellerService(
        MongoDbService mongoDbService,
        OrderService orderService,
        BookService bookService,
        BookReviewService bookReviewService)
    {
        _settings = mongoDbService.Database
            .GetCollection<BestSellerSettings>("best_seller_settings");
        _orderService = orderService;
        _bookService = bookService;
        _bookReviewService = bookReviewService;
    }

    public async Task<BestSellerSettings> GetSettingsAsync()
    {
        var settings = await _settings
            .Find(item => item.Id == SettingsId)
            .FirstOrDefaultAsync();

        if (settings == null)
            return new BestSellerSettings { Id = SettingsId };

        settings.ProductDisplayLimit = settings.ProductDisplayLimit is >= 1 and <= 24
            ? settings.ProductDisplayLimit
            : DefaultProductDisplayLimit;
        settings.FeaturedBooks ??= new List<BestSellerBookPreference>();
        return settings;
    }

    public async Task<BestSellerSectionViewModel> GetHomeSectionAsync(
        string? categoryId,
        bool showCuratedBooks,
        IReadOnlyList<Category> categories)
    {
        var activeCategories = categories
            .Where(category =>
                category.IsActive &&
                !string.IsNullOrWhiteSpace(category.Id))
            .ToList();
        var selectedCategoryId = ObjectId.TryParse(categoryId, out _) &&
                                 activeCategories.Any(category =>
                                     string.Equals(
                                         category.Id,
                                         categoryId,
                                         StringComparison.Ordinal))
            ? categoryId
            : null;

        var settings = await GetSettingsAsync();
        var salesByBook = await _orderService.GetDeliveredSalesByBookAsync();
        var hasCompletedSales = salesByBook.Values.Any(quantity => quantity > 0);
        var preferences = NormalizePreferences(settings.FeaturedBooks);
        var isFeaturedFallback = !showCuratedBooks && !hasCompletedSales;
        var isCuratedView = showCuratedBooks || isFeaturedFallback;

        List<BestSellerBookViewModel> products;
        if (isCuratedView)
        {
            products = await GetFeaturedBooksAsync(
                preferences,
                salesByBook,
                selectedCategoryId);
        }
        else
        {
            products = await GetRankedBooksAsync(
                salesByBook,
                selectedCategoryId,
                int.MaxValue);
        }

        products = products
            .Take(settings.ProductDisplayLimit)
            .ToList();
        await AddRatingSummariesAsync(products);

        return new BestSellerSectionViewModel
        {
            Categories = activeCategories,
            Books = products,
            SelectedCategoryId = selectedCategoryId,
            HasCompletedSales = hasCompletedSales,
            IsCuratedView = isCuratedView,
            IsFeaturedFallback = isFeaturedFallback,
            ProductDisplayLimit = settings.ProductDisplayLimit,
            FeaturedBookCount = preferences.Count
        };
    }

    public async Task<IReadOnlyList<BestSellerBookViewModel>> GetAdminRankingsAsync(
        string? categoryId,
        int limit = 100)
    {
        var salesByBook = await _orderService.GetDeliveredSalesByBookAsync();
        if (salesByBook.Count == 0)
            return Array.Empty<BestSellerBookViewModel>();

        var books = await GetRankedBooksAsync(
            salesByBook,
            categoryId,
            Math.Clamp(limit, 1, 500));
        await AddRatingSummariesAsync(books);
        return books;
    }

    public async Task<(IReadOnlyList<BestSellerBookViewModel> Books, int TotalCount, int Page)>
        GetPublicPageAsync(int page, int pageSize)
    {
        var salesByBook = await _orderService.GetDeliveredSalesByBookAsync();
        if (salesByBook.Count == 0)
            return (Array.Empty<BestSellerBookViewModel>(), 0, 1);

        var rankedBooks = await GetRankedBooksAsync(
            salesByBook,
            categoryId: null,
            limit: int.MaxValue);
        if (rankedBooks.Count == 0)
            return (Array.Empty<BestSellerBookViewModel>(), 0, 1);

        var boundedPageSize = Math.Clamp(pageSize, 1, 48);
        var totalPages = (int)Math.Ceiling(rankedBooks.Count / (double)boundedPageSize);
        var selectedPage = Math.Clamp(page, 1, totalPages);
        var pageBooks = rankedBooks
            .Skip((selectedPage - 1) * boundedPageSize)
            .Take(boundedPageSize)
            .ToList();
        await AddRatingSummariesAsync(pageBooks);

        return (pageBooks, rankedBooks.Count, selectedPage);
    }

    public async Task<bool> SaveSettingsAsync(
        int productDisplayLimit,
        IEnumerable<BestSellerBookPreference> featuredBooks)
    {
        if (productDisplayLimit is < 1 or > 24)
            return false;

        var preferences = featuredBooks
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.BookId, StringComparer.Ordinal)
            .ToList();
        if (preferences.Count > 100 ||
            preferences.Any(item =>
                !ObjectId.TryParse(item.BookId, out _) ||
                item.SortOrder is < 0 or > 10000) ||
            preferences.Select(item => item.BookId)
                .Distinct(StringComparer.Ordinal)
                .Count() != preferences.Count)
        {
            return false;
        }

        var now = DateTime.UtcNow;
        var update = Builders<BestSellerSettings>.Update
            .SetOnInsert(settings => settings.Id, SettingsId)
            .Set(settings => settings.ProductDisplayLimit, productDisplayLimit)
            .Set(settings => settings.FeaturedBooks, preferences)
            .Set(settings => settings.UpdatedAtUtc, now);
        await _settings.UpdateOneAsync(
            settings => settings.Id == SettingsId,
            update,
            new UpdateOptions { IsUpsert = true });
        return true;
    }

    private async Task<List<BestSellerBookViewModel>> GetRankedBooksAsync(
        IReadOnlyDictionary<string, long> salesByBook,
        string? categoryId,
        int limit)
    {
        var books = await _bookService.GetByIdsAsync(salesByBook.Keys);
        return books
            .Where(book =>
                IsDisplayableBook(book) &&
                (categoryId == null ||
                 string.Equals(book.Category, categoryId, StringComparison.Ordinal)))
            .OrderByDescending(book => salesByBook[book.Id!])
            .ThenBy(book => book.Title, StringComparer.CurrentCultureIgnoreCase)
            .Take(limit)
            .Select((book, index) => new BestSellerBookViewModel
            {
                Book = book,
                SoldCount = salesByBook[book.Id!],
                Rank = index + 1
            })
            .ToList();
    }

    private async Task<List<BestSellerBookViewModel>> GetFeaturedBooksAsync(
        IReadOnlyList<BestSellerBookPreference> preferences,
        IReadOnlyDictionary<string, long> salesByBook,
        string? categoryId)
    {
        if (preferences.Count == 0)
            return new List<BestSellerBookViewModel>();

        var books = await _bookService.GetByIdsAsync(
            preferences.Select(item => item.BookId));
        var booksById = books
            .Where(IsDisplayableBook)
            .ToDictionary(book => book.Id!, StringComparer.Ordinal);

        return preferences
            .Where(preference =>
                booksById.ContainsKey(preference.BookId) &&
                (categoryId == null ||
                 string.Equals(
                     booksById[preference.BookId].Category,
                     categoryId,
                     StringComparison.Ordinal)))
            .Select((preference, index) => new BestSellerBookViewModel
            {
                Book = booksById[preference.BookId],
                SoldCount = salesByBook.TryGetValue(preference.BookId, out var quantity)
                    ? quantity
                    : 0,
                IsAdminFeatured = true,
                FeaturedOrder = index + 1
            })
            .ToList();
    }

    private async Task AddRatingSummariesAsync(
        IReadOnlyCollection<BestSellerBookViewModel> products)
    {
        if (products.Count == 0)
            return;

        var summaries = await _bookReviewService.GetRatingSummariesAsync(
            products
                .Select(product => product.Book.Id)
                .OfType<string>());
        foreach (var product in products)
        {
            if (product.Book.Id is string bookId &&
                summaries.TryGetValue(bookId, out var summary))
            {
                product.AverageRating = summary.AverageRating;
                product.ReviewCount = summary.ReviewCount;
            }
        }
    }

    private static bool IsDisplayableBook(Book book) =>
        book.IsActive &&
        ObjectId.TryParse(book.Id, out _) &&
        !string.IsNullOrWhiteSpace(book.Title) &&
        book.Price > 0;

    private static List<BestSellerBookPreference> NormalizePreferences(
        IEnumerable<BestSellerBookPreference>? preferences) =>
        (preferences ?? Array.Empty<BestSellerBookPreference>())
            .Where(item =>
                ObjectId.TryParse(item.BookId, out _) &&
                item.SortOrder >= 0)
            .GroupBy(item => item.BookId, StringComparer.Ordinal)
            .Select(group => group
                .OrderBy(item => item.SortOrder)
                .First())
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.BookId, StringComparer.Ordinal)
            .ToList();
}
