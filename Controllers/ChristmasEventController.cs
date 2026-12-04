using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers;

[Route("Events")]
public sealed class ChristmasEventController : Controller
{
    private static readonly TimeSpan VietnamUtcOffset = TimeSpan.FromHours(7);
    private static readonly DateTimeOffset DefaultChristmasTargetUtc =
        new(2026, 12, 24, 17, 0, 0, TimeSpan.Zero);

    private readonly EventService _eventService;
    private readonly ChristmasService _christmasService;
    private readonly BannerService _bannerService;
    private readonly BookService _bookService;
    private readonly CategoryService _categoryService;
    private readonly ILogger<ChristmasEventController> _logger;

    public ChristmasEventController(
        EventService eventService,
        ChristmasService christmasService,
        BannerService bannerService,
        BookService bookService,
        CategoryService categoryService,
        ILogger<ChristmasEventController> logger)
    {
        _eventService = eventService;
        _christmasService = christmasService;
        _bannerService = bannerService;
        _bookService = bookService;
        _categoryService = categoryService;
        _logger = logger;
    }

    [HttpGet("{slug}", Name = "PublicEventDetail")]
    public async Task<IActionResult> Detail(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug) ||
            slug.Length > 80 ||
            !Regex.IsMatch(slug, "^[a-zA-Z0-9]+(?:-[a-zA-Z0-9]+)*$"))
        {
            return NotFound();
        }

        Event? eventItem;
        try
        {
            eventItem = await _eventService.GetBySlugAsync(slug, includeInactive: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải sự kiện {EventSlug}.", slug);
            if (!slug.Equals("christmas", StringComparison.OrdinalIgnoreCase))
                return StatusCode(StatusCodes.Status503ServiceUnavailable);

            eventItem = null;
        }

        if (eventItem != null && !eventItem.IsActive)
            return NotFound();

        var isChristmasEvent =
            slug.Equals("christmas", StringComparison.OrdinalIgnoreCase) ||
            eventItem?.Title?.Contains("Giáng Sinh", StringComparison.OrdinalIgnoreCase) == true ||
            eventItem?.Title?.Contains("Christmas", StringComparison.OrdinalIgnoreCase) == true;
        if (!isChristmasEvent)
            return NotFound();

        var nowUtc = DateTime.UtcNow;
        var campaignViewModel = await GetChristmasCampaignAsync(nowUtc);
        var seasonalBanner = await GetSeasonalBannerAsync();
        var campaignCategories = campaignViewModel?.Categories
            .Select(category => new ChristmasEventCategoryViewModel
            {
                FilterId = category.Id,
                Name = category.Name,
                ImageUrl = category.ImageUrl,
                BookCategoryId = category.BookCategoryId
            })
            .ToList() ?? new List<ChristmasEventCategoryViewModel>();

        var products = campaignViewModel?.Products
            .Select(product => new ChristmasEventProductViewModel
            {
                Book = product.Book,
                Price = product.Price,
                CompareAtPrice = product.CompareAtPrice,
                CategoryFilterId = GetCampaignCategoryFilter(
                    campaignViewModel,
                    product)
            })
            .ToList() ?? new List<ChristmasEventProductViewModel>();

        if (products.Count == 0)
        {
            try
            {
                products = (await _bookService.GetBestSellersAsync(12))
                    .Where(book =>
                        book.IsActive &&
                        !string.IsNullOrWhiteSpace(book.Id) &&
                        !string.IsNullOrWhiteSpace(book.Title) &&
                        book.Price > 0)
                    .Select(book => new ChristmasEventProductViewModel
                    {
                        Book = book,
                        Price = book.Price,
                        CompareAtPrice = book.OriginalPrice > book.Price
                            ? book.OriginalPrice
                            : null,
                        CategoryFilterId = book.Category
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể tải sách cho sự kiện Giáng Sinh.");
            }
        }

        var productCategoryIds = products
            .Select(product => product.CategoryFilterId)
            .Where(categoryId => !string.IsNullOrWhiteSpace(categoryId))
            .ToHashSet(StringComparer.Ordinal);
        var categories = campaignCategories
            .Where(category => productCategoryIds.Contains(category.FilterId))
            .ToList();

        if (categories.Count == 0 && productCategoryIds.Count > 0)
        {
            try
            {
                var activeCategories = await _categoryService.GetActiveAsync();
                categories = activeCategories
                    .Where(category =>
                        !string.IsNullOrWhiteSpace(category.Id) &&
                        productCategoryIds.Contains(category.Id) &&
                        !string.IsNullOrWhiteSpace(category.Name))
                    .Select(category => new ChristmasEventCategoryViewModel
                    {
                        FilterId = category.Id!,
                        Name = category.Name,
                        BookCategoryId = category.Id
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể tải danh mục cho sự kiện Giáng Sinh.");
            }
        }

        var heroImageUrl = FirstNonEmpty(
            eventItem?.ImageUrl,
            campaignViewModel?.HeroBanners.FirstOrDefault(),
            seasonalBanner?.ImageUrl);
        var galleryImages = (campaignViewModel?.HeroBanners.Skip(1) ??
                             Enumerable.Empty<string>())
            .Concat(new[] { campaignViewModel?.DecorationImageUrl })
            .Where(image => !string.IsNullOrWhiteSpace(image))
            .OfType<string>()
            .Where(image => !string.Equals(
                image,
                heroImageUrl,
                StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var countdownTargetUtc = eventItem != null &&
                                 eventItem.EndDate > DateTime.MinValue
            ? new DateTimeOffset(
                DateTime.SpecifyKind(eventItem.EndDate, DateTimeKind.Utc))
            : DefaultChristmasTargetUtc;
        var startDateVietnam = eventItem != null &&
                               eventItem.StartDate > DateTime.MinValue
            ? FormatVietnamDate(eventItem.StartDate)
            : null;
        var endDateVietnam = eventItem != null &&
                             eventItem.EndDate > DateTime.MinValue
            ? FormatVietnamDate(eventItem.EndDate)
            : FormatVietnamDate(DefaultChristmasTargetUtc.UtcDateTime);

        ViewData["Title"] = eventItem?.Title;

        var viewModel = new ChristmasEventPageViewModel
        {
            Title = eventItem?.Title ?? string.Empty,
            Description = eventItem?.Description ?? string.Empty,
            Content = eventItem?.Content ?? string.Empty,
            Location = eventItem?.Location,
            RegistrationUrl = GetSafeUrl(eventItem?.RegistrationUrl),
            HeroImageUrl = heroImageUrl,
            PromotionBannerUrl = campaignViewModel?.PromotionBannerUrl,
            CampaignDescription = campaignViewModel?.ShortDescription,
            CountdownTargetUtc = countdownTargetUtc.ToString(
                "O",
                CultureInfo.InvariantCulture),
            StartDateVietnam = startDateVietnam,
            EndDateVietnam = endDateVietnam,
            GalleryImages = galleryImages,
            Categories = categories,
            Products = products
        };
        return View("~/Views/Events/Christmas.cshtml", viewModel);
    }

    private async Task<ChristmasHomeViewModel?> GetChristmasCampaignAsync(DateTime nowUtc)
    {
        try
        {
            var campaign = (await _christmasService.GetAllAsync())
                .Where(item =>
                    item.IsActive &&
                    DateTime.SpecifyKind(item.StartsAtUtc, DateTimeKind.Utc) <= nowUtc &&
                    DateTime.SpecifyKind(item.EndsAtUtc, DateTimeKind.Utc) >= nowUtc)
                .OrderBy(item => item.SortOrder)
                .ThenByDescending(item => item.StartsAtUtc)
                .FirstOrDefault();
            return campaign == null
                ? null
                : await _christmasService.BuildHomeViewModelAsync(campaign);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải nội dung chiến dịch Giáng Sinh.");
            return null;
        }
    }

    private async Task<Banner?> GetSeasonalBannerAsync()
    {
        try
        {
            var banners = await _bannerService.GetActiveAsync("hero");
            return banners.FirstOrDefault(banner =>
                       ContainsChristmasText(banner.Title, banner.Description)) ??
                   banners.FirstOrDefault(banner =>
                       Uri.UnescapeDataString(banner.ImageUrl ?? string.Empty)
                           .EndsWith("/banner 1.png", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải banner Giáng Sinh từ collection banners.");
            return null;
        }
    }

    private static string? GetCampaignCategoryFilter(
        ChristmasHomeViewModel campaign,
        ChristmasProductViewModel product)
    {
        if (!string.IsNullOrWhiteSpace(product.ChristmasCategoryId))
            return product.ChristmasCategoryId;

        return campaign.Categories.FirstOrDefault(category =>
                   !string.IsNullOrWhiteSpace(category.BookCategoryId) &&
                   string.Equals(
                       category.BookCategoryId,
                       product.Book.Category,
                       StringComparison.Ordinal))
               ?.Id ?? product.Book.Category;
    }

    private static bool ContainsChristmasText(params string?[] values) =>
        values.Any(value =>
            value?.Contains("Giáng Sinh", StringComparison.OrdinalIgnoreCase) == true ||
            value?.Contains("Christmas", StringComparison.OrdinalIgnoreCase) == true);

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static string? GetSafeUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var url = value.Trim();
        if (url.StartsWith("/", StringComparison.Ordinal))
            return !url.StartsWith("//", StringComparison.Ordinal) &&
                   !url.Contains('\\')
                ? url
                : null;

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttps ||
                uri.Scheme == Uri.UriSchemeHttp)
            ? url
            : null;
    }

    private static string FormatVietnamDate(DateTime utcDateTime) =>
        new DateTimeOffset(
                DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc))
            .ToOffset(VietnamUtcOffset)
            .ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}
