using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers;

public sealed class FlashSaleController : Controller
{
    private const int PageSize = 20;
    private readonly FlashSaleService _flashSaleService;
    private readonly ILogger<FlashSaleController> _logger;

    public FlashSaleController(
        FlashSaleService flashSaleService,
        ILogger<FlashSaleController> logger)
    {
        _flashSaleService = flashSaleService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? q, int page = 1)
    {
        var now = DateTime.UtcNow;
        var model = new FlashSalePublicPageViewModel
        {
            Search = (q ?? string.Empty).Trim(),
            Page = Math.Max(1, page),
            PageSize = PageSize,
            ServerNowUtc = now
        };

        if (model.Search.Length > 100)
            model.Search = model.Search[..100];

        try
        {
            var campaigns = await _flashSaleService.GetPublicCampaignsAsync(now);
            var products = campaigns
                .SelectMany(campaign => campaign.Products)
                .OrderBy(product => product.SortOrder)
                .ThenBy(product => product.Title)
                .AsEnumerable();

            if (model.Search.Length > 0)
            {
                products = products.Where(product =>
                    product.Title.Contains(
                        model.Search,
                        StringComparison.OrdinalIgnoreCase) ||
                    product.Author.Contains(
                        model.Search,
                        StringComparison.OrdinalIgnoreCase) ||
                    product.ISBN.Contains(
                        model.Search,
                        StringComparison.OrdinalIgnoreCase));
            }

            var result = products.ToList();
            model.TotalItems = result.Count;
            model.Page = Math.Min(model.Page, Math.Max(
                1,
                (int)Math.Ceiling((double)model.TotalItems / PageSize)));
            model.Products = result
                .Skip((model.Page - 1) * PageSize)
                .Take(PageSize)
                .ToList();
            model.TimerCampaign = campaigns
                .OrderByDescending(campaign => campaign.IsLive)
                .ThenBy(campaign => campaign.IsLive
                    ? campaign.EndsAtUtc
                    : campaign.StartsAtUtc)
                .ThenBy(campaign => campaign.SortOrder)
                .FirstOrDefault();
            model.TimerCampaign ??=
                await _flashSaleService.GetMostRecentExpiredCampaignAsync(now);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải danh sách Flash Sale.");
            ViewData["FlashSaleError"] =
                "Hiện chưa thể tải Flash Sale. Vui lòng thử lại sau.";
        }

        return View(model);
    }
}
