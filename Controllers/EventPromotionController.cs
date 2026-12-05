using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers;

[AllowAnonymous]
[Route("su-kien")]
public sealed class EventPromotionController : Controller
{
    private static readonly TimeSpan VietnamUtcOffset = TimeSpan.FromHours(7);

    private readonly EventService _eventService;
    private readonly BookService _bookService;
    private readonly FlashSaleService _flashSaleService;
    private readonly VoucherService _voucherService;
    private readonly BestSellerService _bestSellerService;
    private readonly ChristmasWheelService _christmasWheelService;
    private readonly ILogger<EventPromotionController> _logger;

    public EventPromotionController(
        EventService eventService,
        BookService bookService,
        FlashSaleService flashSaleService,
        VoucherService voucherService,
        BestSellerService bestSellerService,
        ChristmasWheelService christmasWheelService,
        ILogger<EventPromotionController> logger)
    {
        _eventService = eventService;
        _bookService = bookService;
        _flashSaleService = flashSaleService;
        _voucherService = voucherService;
        _bestSellerService = bestSellerService;
        _christmasWheelService = christmasWheelService;
        _logger = logger;
    }

    [HttpGet("{slug}", Name = "PublicPromotionDetail")]
    public async Task<IActionResult> Detail(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug) ||
            slug.Length > 80 ||
            !Regex.IsMatch(slug, "^[a-zA-Z0-9]+(?:-[a-zA-Z0-9]+)*$"))
        {
            return NotFound();
        }

        try
        {
            var eventItem = await _eventService.GetBySlugAsync(
                slug,
                includeInactive: true);

            if (eventItem == null)
                return NotFound();
            if (!eventItem.IsActive)
            {
                Response.StatusCode = StatusCodes.Status404NotFound;
                return View("~/Views/Events/Unavailable.cshtml");
            }

            var nowUtc = DateTime.UtcNow;
            var startsAtUtc = AsUtc(eventItem.StartDate);
            var endsAtUtc = AsUtc(eventItem.EndDate);
            var isUpcoming = startsAtUtc > nowUtc;
            var isEnded = endsAtUtc < nowUtc;
            var products = isUpcoming || isEnded
                ? Array.Empty<EventPromotionProductViewModel>()
                : await GetPromotionProductsAsync(eventItem.PromotionBookIds, nowUtc);
            var vouchers = isUpcoming || isEnded
                ? Array.Empty<Voucher>()
                : await GetPromotionVouchersAsync(eventItem.PromotionVoucherIds, nowUtc);
            var bestSellerPage = isUpcoming || isEnded
                ? (Books: (IReadOnlyList<BestSellerBookViewModel>)Array.Empty<BestSellerBookViewModel>(),
                   TotalCount: 0,
                   Page: 1)
                : await _bestSellerService.GetPublicPageAsync(1, 8);
            var wheelProgram = await _christmasWheelService.GetActiveProgramAsync(nowUtc);
            var hasActiveWheel = wheelProgram?.Prizes.Any(prize =>
                prize.IsActive &&
                prize.ProbabilityBasisPoints > 0 &&
                (prize.RemainingQuantity == null ||
                 prize.RemainingQuantity > 0)) == true;

            var viewModel = new EventPromotionPageViewModel
            {
                Event = eventItem,
                IsUpcoming = isUpcoming,
                IsLive = !isUpcoming && !isEnded,
                IsEnded = isEnded,
                Products = products,
                Vouchers = vouchers,
                BestSellerBooks = bestSellerPage.Books,
                HasActiveWheel = hasActiveWheel,
                CountdownTargetUtc = (isUpcoming ? startsAtUtc : endsAtUtc)
                    .ToString("O", CultureInfo.InvariantCulture),
                StartDateLocal = FormatVietnamDate(startsAtUtc),
                EndDateLocal = FormatVietnamDate(endsAtUtc),
                RegistrationUrl = GetSafeUrl(eventItem.RegistrationUrl)
            };

            ViewData["Title"] = eventItem.Title;
            return View("~/Views/Events/Promotion.cshtml", viewModel);
        }
        catch (MongoException ex)
        {
            _logger.LogError(ex, "Unable to load public event {EventSlug}.", slug);
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    private async Task<IReadOnlyList<EventPromotionProductViewModel>>
        GetPromotionProductsAsync(IEnumerable<string>? selectedBookIds, DateTime nowUtc)
    {
        var bookIds = (selectedBookIds ?? Enumerable.Empty<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .Take(48)
            .ToList();
        if (bookIds.Count == 0)
            return Array.Empty<EventPromotionProductViewModel>();

        var books = await _bookService.GetByIdsAsync(bookIds);
        var booksById = books
            .Where(book => book.Id != null)
            .ToDictionary(book => book.Id!, StringComparer.Ordinal);
        var products = new List<EventPromotionProductViewModel>();

        foreach (var bookId in bookIds)
        {
            if (!booksById.TryGetValue(bookId, out var book) ||
                !book.IsActive ||
                book.Stock <= 0 ||
                book.Price <= 0)
            {
                continue;
            }

            var offer = await _flashSaleService.GetActiveOfferForBookAsync(
                bookId,
                book.Price,
                nowUtc);
            if (offer == null ||
                offer.FlashPrice <= 0 ||
                offer.FlashPrice >= book.Price ||
                offer.RemainingQuantity == 0)
            {
                continue;
            }

            products.Add(new EventPromotionProductViewModel
            {
                Book = book,
                Offer = offer
            });
        }

        return products;
    }

    private async Task<IReadOnlyList<Voucher>> GetPromotionVouchersAsync(
        IEnumerable<string>? selectedVoucherIds,
        DateTime nowUtc)
    {
        var voucherIds = (selectedVoucherIds ?? Enumerable.Empty<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .Take(20)
            .ToList();
        if (voucherIds.Count == 0)
            return Array.Empty<Voucher>();

        var vouchers = await _voucherService.GetByIdsAsync(voucherIds);
        var vouchersById = vouchers
            .Where(voucher => voucher.Id != null)
            .ToDictionary(voucher => voucher.Id!, StringComparer.Ordinal);

        return voucherIds
            .Where(vouchersById.ContainsKey)
            .Select(id => vouchersById[id])
            .Where(voucher =>
                voucher.IsActive &&
                voucher.IsPublic &&
                voucher.StartsAtUtc <= nowUtc &&
                voucher.EndsAtUtc > nowUtc &&
                voucher.PerUserLimit > 0 &&
                (voucher.UsageLimit == null ||
                 voucher.UsedCount < voucher.UsageLimit.Value) &&
                IsValidVoucherDiscount(voucher))
            .ToList();
    }

    private static bool IsValidVoucherDiscount(Voucher voucher)
    {
        if (voucher.DiscountValue <= 0 ||
            voucher.MinimumOrderAmount < 0 ||
            voucher.MaximumDiscountAmount is < 0)
        {
            return false;
        }

        return voucher.DiscountType switch
        {
            "Percentage" or "Percent" => voucher.DiscountValue <= 100,
            "FixedAmount" or "Amount" => true,
            _ => false
        };
    }

    private static DateTime AsUtc(DateTime value) =>
        DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static string FormatVietnamDate(DateTime utcDateTime) =>
        new DateTimeOffset(utcDateTime)
            .ToOffset(VietnamUtcOffset)
            .ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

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
}
