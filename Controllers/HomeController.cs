using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers;

public class HomeController : Controller
{
    private readonly BookService _bookService;
    private readonly CategoryService _categoryService;
    private readonly BestSellerService _bestSellerService;
    private readonly BannerService _bannerService;
    private readonly FlashSaleService _flashSaleService;
    private readonly ChristmasService _christmasService;
    private readonly EventService _eventService;
    private readonly ILogger<HomeController> _logger;

    public HomeController(
        BookService bookService,
        CategoryService categoryService,
        BestSellerService bestSellerService,
        BannerService bannerService,
        FlashSaleService flashSaleService,
        ChristmasService christmasService,
        EventService eventService,
        ILogger<HomeController> logger)
    {
        _bookService = bookService;
        _categoryService = categoryService;
        _bestSellerService = bestSellerService;
        _bannerService = bannerService;
        _flashSaleService = flashSaleService;
        _christmasService = christmasService;
        _eventService = eventService;
        _logger = logger;
    }

    public async Task<IActionResult> Index(
        string? bestSellerCategoryId,
        bool bestSellerFeatured = false)
    {
        var model = new HomePageViewModel();

        try
        {
            var categoriesTask = _categoryService.GetAllAsync();
            var newBooksTask = _bookService.GetNewArrivalsAsync();
            var featuredBooksTask = _bookService.GetFeaturedAsync();

            await Task.WhenAll(categoriesTask, newBooksTask, featuredBooksTask);

            model.Categories = await categoriesTask;
            model.NewBooks = await newBooksTask;
            model.FeaturedBooks = await featuredBooksTask;

            var categoryNames = model.Categories
                .Where(category => !string.IsNullOrWhiteSpace(category.Id))
                .ToDictionary(category => category.Id!, category => category.Name);

            foreach (var book in model.BestSellers
                .Concat(model.NewBooks)
                .Concat(model.FeaturedBooks))
            {
                book.CategoryName = categoryNames.TryGetValue(book.Category, out var name)
                    ? name
                    : "Danh mục sách";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải danh mục và sách cho trang chủ.");
            ViewData["CatalogError"] = "Hiện chưa thể tải sản phẩm. Vui lòng thử lại sau.";
        }

        try
        {
            model.BestSellerSection = await _bestSellerService.GetHomeSectionAsync(
                bestSellerCategoryId,
                bestSellerFeatured,
                model.Categories);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải dữ liệu sách bán chạy cho trang chủ.");
            ViewData["BestSellerError"] =
                "Hiện chưa thể tải bảng xếp hạng sách bán chạy. Vui lòng thử lại sau.";
        }

        try
        {
            var heroTask = _bannerService.GetActiveAsync("hero");
            var promoTask = _bannerService.GetActiveAsync("promo");
            var middleTask = _bannerService.GetActiveAsync("middle");
            var footerTask = _bannerService.GetActiveAsync("footer");
            await Task.WhenAll(heroTask, promoTask, middleTask, footerTask);

            model.HeroBanners = await heroTask;
            model.PromoBanners = await promoTask;
            model.MiddleBanners = await middleTask;
            model.FooterBanners = await footerTask;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải banner cho trang chủ.");
        }

        try
        {
            var christmasEvent = await _eventService.GetChristmasAsync();
            if (!string.IsNullOrWhiteSpace(christmasEvent?.Slug) &&
                Regex.IsMatch(christmasEvent.Slug, "^[a-z0-9]+(?:-[a-z0-9]+)*$"))
            {
                model.ChristmasEventSlug = christmasEvent.Slug;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải liên kết sự kiện Giáng Sinh.");
        }

        try
        {
            var promotionEvent = await _eventService.GetBySlugAsync("12-12");
            if (promotionEvent != null &&
                promotionEvent.EndDate >= DateTime.UtcNow)
            {
                model.PromotionEventSlug = promotionEvent.Slug;
                model.PromotionEventBannerIds = (promotionEvent.HomepageBannerIds ??
                                                  new List<string>())
                    .ToHashSet(StringComparer.Ordinal);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải liên kết banner sự kiện 12.12.");
        }

        try
        {
            model.FlashSaleCampaign = await _flashSaleService.GetHomeCampaignAsync(
                DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải Flash Sale cho trang chủ.");
        }

        try
        {
            model.ChristmasCampaign = await _christmasService.GetHomeCampaignAsync(
                DateTime.UtcNow);
            if (model.FlashSaleCampaign?.IsLive == true &&
                model.ChristmasCampaign is not null)
            {
                var activePrices = model.FlashSaleCampaign.Products
                    .Where(product => product.IsLive)
                    .GroupBy(product => product.BookId, StringComparer.Ordinal)
                    .ToDictionary(
                        group => group.Key,
                        group => group.First().FlashPrice,
                        StringComparer.Ordinal);

                foreach (var product in model.ChristmasCampaign.Products)
                {
                    if (activePrices.TryGetValue(product.Book.Id ?? string.Empty, out var flashPrice) &&
                        flashPrice > 0 &&
                        flashPrice < product.Book.Price)
                    {
                        product.Price = flashPrice;
                        product.CompareAtPrice = product.Book.Price;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải Không gian Giáng Sinh cho trang chủ.");
        }

        return View(model);
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
