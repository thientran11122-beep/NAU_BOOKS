using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers;

[AllowAnonymous]
[Route("")]
public sealed class InformationController : Controller
{
    private const int ArticlesPerPage = 3;

    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly SiteSettingsService _siteSettingsService;
    private readonly ContactMessageService _contactMessageService;
    private readonly ILogger<InformationController> _logger;

    public InformationController(
        IStringLocalizer<SharedResource> localizer,
        SiteSettingsService siteSettingsService,
        ContactMessageService contactMessageService,
        ILogger<InformationController> logger)
    {
        _localizer = localizer;
        _siteSettingsService = siteSettingsService;
        _contactMessageService = contactMessageService;
        _logger = logger;
    }

    [HttpGet("gioi-thieu", Name = "InformationAbout")]
    public IActionResult About()
    {
        return View(new InformationPageViewModel
        {
            Header = CreateHeader(
                "Information.About.Title",
                "Information.About.Intro")
        });
    }

    [HttpGet("lien-he", Name = "InformationContact")]
    public async Task<IActionResult> Contact(
        CancellationToken cancellationToken)
    {
        return View(await CreateContactPageAsync(
            new ContactFormViewModel(),
            cancellationToken));
    }

    [HttpPost("lien-he", Name = "InformationContactSubmit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Contact(
        [Bind(Prefix = "Form")] ContactFormViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(await CreateContactPageAsync(model, cancellationToken));
        }

        var message = new ContactMessage
        {
            FullName = model.FullName.Trim(),
            Email = model.Email.Trim(),
            Phone = model.Phone.Trim(),
            Subject = model.Subject.Trim(),
            Message = model.Message.Trim(),
            SubmittedAtUtc = DateTime.UtcNow
        };

        try
        {
            await _contactMessageService.CreateAsync(message, cancellationToken);
            TempData["ContactSuccess"] =
                _localizer["Information.Contact.Success"].Value;
            return RedirectToAction(nameof(Contact));
        }
        catch (MongoException ex)
        {
            _logger.LogError(ex, "Could not save a customer contact message.");
            ModelState.AddModelError(
                string.Empty,
                _localizer["Information.Contact.Failure"].Value);
            return View(await CreateContactPageAsync(model, cancellationToken));
        }
    }

    [HttpGet("tin-tuc", Name = "InformationNews")]
    public IActionResult News(int page = 1)
    {
        var articles = CreateArticles();
        var totalPages = (int)Math.Ceiling(
            articles.Count / (double)ArticlesPerPage);
        var currentPage = Math.Clamp(page, 1, totalPages);

        return View(new NewsListViewModel
        {
            Header = CreateHeader(
                "Information.News.Title",
                "Information.News.Intro"),
            Articles = articles
                .Skip((currentPage - 1) * ArticlesPerPage)
                .Take(ArticlesPerPage)
                .ToList(),
            CurrentPage = currentPage,
            TotalPages = totalPages
        });
    }

    [HttpGet("tin-tuc/{slug}", Name = "InformationNewsDetails")]
    public IActionResult NewsDetails(string slug)
    {
        var article = CreateArticles().FirstOrDefault(
            item => string.Equals(
                item.Slug,
                slug,
                StringComparison.OrdinalIgnoreCase));

        if (article == null)
        {
            return NotFound();
        }

        ViewData["Title"] = article.Title;

        return View(new NewsDetailsViewModel
        {
            Header = new InformationHeaderViewModel
            {
                Title = article.Title,
                Intro = article.Summary
            },
            Article = article
        });
    }

    [HttpGet("huong-dan-mua-hang", Name = "InformationPurchaseGuide")]
    public IActionResult PurchaseGuide()
    {
        return View(StaticPage("Information.Guide"));
    }

    [HttpGet("chinh-sach-van-chuyen", Name = "InformationShipping")]
    public IActionResult ShippingPolicy()
    {
        return View(StaticPage("Information.Shipping"));
    }

    [HttpGet("chinh-sach-doi-tra", Name = "InformationReturns")]
    public IActionResult ReturnPolicy()
    {
        return View(StaticPage("Information.Returns"));
    }

    [HttpGet("chinh-sach-bao-mat", Name = "InformationPrivacy")]
    public IActionResult PrivacyPolicy()
    {
        return View(StaticPage("Information.Privacy"));
    }

    private InformationPageViewModel StaticPage(string resourcePrefix)
    {
        return new InformationPageViewModel
        {
            Header = CreateHeader(
                $"{resourcePrefix}.Title",
                $"{resourcePrefix}.Intro")
        };
    }

    private InformationHeaderViewModel CreateHeader(
        string titleKey,
        string introKey)
    {
        var title = _localizer[titleKey].Value;
        ViewData["Title"] = title;

        return new InformationHeaderViewModel
        {
            Title = title,
            Intro = _localizer[introKey].Value
        };
    }

    private async Task<ContactPageViewModel> CreateContactPageAsync(
        ContactFormViewModel form,
        CancellationToken cancellationToken)
    {
        return new ContactPageViewModel
        {
            Header = CreateHeader(
                "Information.Contact.Title",
                "Information.Contact.Intro"),
            Form = form,
            SiteSettings = await _siteSettingsService.GetAsync(cancellationToken),
            SuccessMessage = TempData["ContactSuccess"] as string
        };
    }

    private List<InformationNewsItemViewModel> CreateArticles()
    {
        return new List<InformationNewsItemViewModel>
        {
            CreateArticle(
                "chon-sach-phu-hop",
                "Information.News.Article1",
                "reading.svg",
                new DateTime(2026, 11, 24, 0, 0, 0, DateTimeKind.Utc)),
            CreateArticle(
                "xay-dung-thoi-quen-doc",
                "Information.News.Article2",
                "habit.svg",
                new DateTime(2026, 10, 12, 0, 0, 0, DateTimeKind.Utc)),
            CreateArticle(
                "bao-quan-sach",
                "Information.News.Article3",
                "bookcare.svg",
                new DateTime(2026, 9, 3, 0, 0, 0, DateTimeKind.Utc)),
            CreateArticle(
                "khong-gian-doc-sach",
                "Information.News.Article4",
                "reading-space.svg",
                new DateTime(2026, 7, 18, 0, 0, 0, DateTimeKind.Utc))
        };
    }

    private InformationNewsItemViewModel CreateArticle(
        string slug,
        string resourcePrefix,
        string imageName,
        DateTime publishedAt)
    {
        return new InformationNewsItemViewModel
        {
            Slug = slug,
            Title = _localizer[$"{resourcePrefix}.Title"].Value,
            Summary = _localizer[$"{resourcePrefix}.Summary"].Value,
            Content = _localizer[$"{resourcePrefix}.Content"].Value,
            ImageUrl = $"/images/information/{imageName}",
            PublishedAt = publishedAt
        };
    }
}
