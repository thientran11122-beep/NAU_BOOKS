using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public sealed class EventsController : Controller
{
    private const long MaxImageSizeBytes = 5 * 1024 * 1024;
    private static readonly TimeSpan VietnamUtcOffset = TimeSpan.FromHours(7);
    private readonly EventService _eventService;
    private readonly BookService _bookService;
    private readonly VoucherService _voucherService;
    private readonly BannerService _bannerService;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<EventsController> _logger;

    public EventsController(
        EventService eventService,
        BookService bookService,
        VoucherService voucherService,
        BannerService bannerService,
        IWebHostEnvironment environment,
        ILogger<EventsController> logger)
    {
        _eventService = eventService;
        _bookService = bookService;
        _voucherService = voucherService;
        _bannerService = bannerService;
        _environment = environment;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return View(await _eventService.GetAllAsync());
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var dates = GetNext1212Dates();
        var campaignBannerUrl = GetImageOptions()
            .FirstOrDefault(option =>
                option.Text.Contains("12.12", StringComparison.OrdinalIgnoreCase) ||
                option.Text.Contains("12-12", StringComparison.OrdinalIgnoreCase))
            ?.Value ?? string.Empty;
        var model = new Event
        {
            Title = "12.12 – DEAL XỊN & QUÀ XỊN",
            Slug = "12-12",
            Description = "Săn deal cực hot – Nhận quà hấp dẫn cùng NAU BOOKS.",
            Content = "Khám phá sách ưu đãi 12.12 và các mã giảm giá đang hoạt động.",
            StartDate = dates.Start,
            EndDate = dates.End,
            ImageUrl = campaignBannerUrl,
            IsActive = true,
            PopupEnabled = false
        };

        await PopulateFormOptionsAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Event eventItem, IFormFile? imageFile)
    {
        NormalizeAndValidate(eventItem);
        await ValidatePromotionBooksAsync(eventItem);
        await ValidatePromotionVouchersAsync(eventItem);
        await ValidateHomepageBannersAsync(eventItem);
        if (imageFile is { Length: > 0 })
        {
            eventItem.ImageUrl = string.Empty;
        }
        else if (!IsAllowedImageUrl(eventItem.ImageUrl))
        {
            ModelState.AddModelError(
                nameof(eventItem.ImageUrl),
                "Vui lòng chọn một ảnh có sẵn trong thư mục wwwroot/images.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateFormOptionsAsync(eventItem);
            return View(eventItem);
        }

        string? uploadedImageUrl = null;
        try
        {
            if (imageFile is { Length: > 0 })
            {
                uploadedImageUrl = await UploadImageAsync(imageFile);
                if (uploadedImageUrl == null)
                {
                    ModelState.AddModelError(
                        nameof(imageFile),
                        "Ảnh không hợp lệ. Chỉ chấp nhận JPG, PNG hoặc WEBP dưới 5 MB.");
                    await PopulateFormOptionsAsync(eventItem);
                    return View(eventItem);
                }

                eventItem.ImageUrl = uploadedImageUrl;
            }

            eventItem.StartDate = ToUtc(eventItem.StartDate);
            eventItem.EndDate = ToUtc(eventItem.EndDate);
            await _eventService.CreateAsync(eventItem);

            TempData["Success"] = "Đã tạo sự kiện.";
            return RedirectToAction(nameof(Index));
        }
        catch (IOException ex)
        {
            DeleteImage(uploadedImageUrl);
            _logger.LogError(ex, "Không thể lưu ảnh cho sự kiện {EventTitle}.", eventItem.Title);
            ModelState.AddModelError(string.Empty, "Không thể lưu ảnh sự kiện. Vui lòng thử lại.");
            await PopulateFormOptionsAsync(eventItem);
            return View(eventItem);
        }
        catch (MongoException ex)
        {
            DeleteImage(uploadedImageUrl);
            _logger.LogError(ex, "Không thể lưu sự kiện {EventTitle} vào MongoDB.", eventItem.Title);
            ModelState.AddModelError(string.Empty, "Không thể lưu sự kiện vào hệ thống. Vui lòng thử lại.");
            await PopulateFormOptionsAsync(eventItem);
            return View(eventItem);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var eventItem = await _eventService.GetByIdAsync(id);
        if (eventItem == null)
            return NotFound();

        eventItem.Slug ??= IsChristmasTitle(eventItem.Title)
            ? "christmas"
            : $"event-{eventItem.Id}";
        eventItem.StartDate = ToVietnamLocal(eventItem.StartDate);
        eventItem.EndDate = ToVietnamLocal(eventItem.EndDate);

        await PopulateFormOptionsAsync(eventItem);
        return View(eventItem);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        string id,
        Event eventItem,
        IFormFile? imageFile)
    {
        var existingEvent = await _eventService.GetByIdAsync(id);
        if (existingEvent == null)
            return NotFound();

        NormalizeAndValidate(eventItem);
        await ValidatePromotionBooksAsync(eventItem);
        await ValidatePromotionVouchersAsync(eventItem);
        await ValidateHomepageBannersAsync(eventItem);
        var selectedImageUrl = eventItem.ImageUrl;
        if (imageFile is { Length: > 0 })
            selectedImageUrl = existingEvent.ImageUrl;
        else if (!IsAllowedImageUrl(selectedImageUrl))
        {
            ModelState.AddModelError(
                nameof(eventItem.ImageUrl),
                "Vui lòng chọn một ảnh hợp lệ trong thư mục wwwroot/images.");
        }

        if (!ModelState.IsValid)
        {
            eventItem.ImageUrl = existingEvent.ImageUrl;
            await PopulateFormOptionsAsync(eventItem);
            return View(eventItem);
        }

        eventItem.Id = existingEvent.Id;
        eventItem.CreatedAt = existingEvent.CreatedAt;
        eventItem.ImageUrl = selectedImageUrl;
        var previousImageUrl = existingEvent.ImageUrl;
        string? uploadedImageUrl = null;

        try
        {
            if (imageFile is { Length: > 0 })
            {
                uploadedImageUrl = await UploadImageAsync(imageFile);
                if (uploadedImageUrl == null)
                {
                    ModelState.AddModelError(
                        nameof(imageFile),
                        "Ảnh không hợp lệ. Chỉ chấp nhận JPG, PNG hoặc WEBP dưới 5 MB.");
                    await PopulateFormOptionsAsync(eventItem);
                    return View(eventItem);
                }

                eventItem.ImageUrl = uploadedImageUrl;
            }

            eventItem.StartDate = ToUtc(eventItem.StartDate);
            eventItem.EndDate = ToUtc(eventItem.EndDate);
            var updated = await _eventService.UpdateAsync(eventItem);
            if (!updated)
            {
                DeleteImage(uploadedImageUrl);
                ModelState.AddModelError(string.Empty, "Sự kiện không còn tồn tại để cập nhật.");
                eventItem.ImageUrl = previousImageUrl;
                await PopulateFormOptionsAsync(eventItem);
                return View(eventItem);
            }

            if (uploadedImageUrl != null)
                DeleteImage(previousImageUrl);

            TempData["Success"] = "Đã cập nhật sự kiện.";
            return RedirectToAction(nameof(Index));
        }
        catch (IOException ex)
        {
            DeleteImage(uploadedImageUrl);
            _logger.LogError(ex, "Không thể lưu ảnh mới cho sự kiện {EventId}.", id);
            ModelState.AddModelError(string.Empty, "Không thể lưu ảnh sự kiện. Vui lòng thử lại.");
            eventItem.ImageUrl = previousImageUrl;
            await PopulateFormOptionsAsync(eventItem);
            return View(eventItem);
        }
        catch (MongoException ex)
        {
            DeleteImage(uploadedImageUrl);
            _logger.LogError(ex, "Không thể cập nhật sự kiện {EventId} trong MongoDB.", id);
            ModelState.AddModelError(string.Empty, "Không thể cập nhật sự kiện. Vui lòng thử lại.");
            eventItem.ImageUrl = previousImageUrl;
            await PopulateFormOptionsAsync(eventItem);
            return View(eventItem);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(string id)
    {
        if (!await _eventService.ToggleStatusAsync(id))
        {
            TempData["Error"] = "Không tìm thấy sự kiện cần cập nhật.";
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = "Đã cập nhật trạng thái sự kiện.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePopup(string id)
    {
        if (!await _eventService.TogglePopupAsync(id))
        {
            TempData["Error"] = "Không tìm thấy sự kiện cần cập nhật.";
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = "Đã cập nhật trạng thái popup sự kiện.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var eventItem = await _eventService.GetByIdAsync(id);
        if (eventItem == null || !await _eventService.DeleteAsync(id))
        {
            TempData["Error"] = "Không tìm thấy sự kiện cần xóa.";
            return RedirectToAction(nameof(Index));
        }

        DeleteImage(eventItem.ImageUrl);
        TempData["Success"] = "Đã xóa sự kiện.";
        return RedirectToAction(nameof(Index));
    }

    private void NormalizeAndValidate(Event eventItem)
    {
        eventItem.Title = eventItem.Title?.Trim() ?? string.Empty;
        eventItem.Description = eventItem.Description?.Trim() ?? string.Empty;
        eventItem.Content = eventItem.Content?.Trim() ?? string.Empty;
        eventItem.Location = eventItem.Location?.Trim() ?? string.Empty;
        eventItem.Slug = eventItem.Slug?.Trim().ToLowerInvariant();
        eventItem.RegistrationUrl = eventItem.RegistrationUrl?.Trim() ?? string.Empty;
        eventItem.PromotionBookIds = (eventItem.PromotionBookIds ?? new List<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .Take(49)
            .ToList();
        eventItem.PromotionVoucherIds = (eventItem.PromotionVoucherIds ?? new List<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .Take(21)
            .ToList();
        eventItem.HomepageBannerIds = (eventItem.HomepageBannerIds ?? new List<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .Take(101)
            .ToList();

        if (string.IsNullOrWhiteSpace(eventItem.Slug) ||
            eventItem.Slug.Length > 80 ||
            !Regex.IsMatch(eventItem.Slug, "^[a-z0-9]+(?:-[a-z0-9]+)*$"))
        {
            ModelState.AddModelError(
                nameof(eventItem.Slug),
                "Đường dẫn chỉ được chứa chữ thường không dấu, số và dấu gạch ngang.");
        }

        if (eventItem.EndDate <= eventItem.StartDate)
            ModelState.AddModelError(
                nameof(eventItem.EndDate),
                "Ngày kết thúc phải sau ngày bắt đầu.");

        if (eventItem.SortOrder < 0)
            ModelState.AddModelError(nameof(eventItem.SortOrder), "Thứ tự không được âm.");

        if (eventItem.PromotionBookIds.Count > 48)
            ModelState.AddModelError(
                nameof(eventItem.PromotionBookIds),
                "Mỗi sự kiện chỉ được chọn tối đa 48 sách.");

        if (eventItem.PromotionVoucherIds.Count > 20)
            ModelState.AddModelError(
                nameof(eventItem.PromotionVoucherIds),
                "Mỗi sự kiện chỉ được chọn tối đa 20 voucher.");

        if (eventItem.HomepageBannerIds.Count > 100)
            ModelState.AddModelError(
                nameof(eventItem.HomepageBannerIds),
                "Mỗi sự kiện chỉ được liên kết tối đa 100 banner.");

        if (!IsSafeUrl(eventItem.RegistrationUrl))
            ModelState.AddModelError(
                nameof(eventItem.RegistrationUrl),
                "Liên kết chỉ được dùng URL nội bộ hoặc HTTP/HTTPS.");
    }

    private async Task ValidatePromotionBooksAsync(Event eventItem)
    {
        if (eventItem.PromotionBookIds.Count == 0)
            return;

        var books = await _bookService.GetByIdsAsync(eventItem.PromotionBookIds);
        var activeBookIds = books
            .Where(book => book.IsActive && !string.IsNullOrWhiteSpace(book.Id))
            .Select(book => book.Id!)
            .ToHashSet(StringComparer.Ordinal);
        if (eventItem.PromotionBookIds.Any(id => !activeBookIds.Contains(id)))
        {
            ModelState.AddModelError(
                nameof(eventItem.PromotionBookIds),
                "Chỉ có thể chọn sách đang hoạt động trong hệ thống.");
        }
    }

    private async Task ValidatePromotionVouchersAsync(Event eventItem)
    {
        if (eventItem.PromotionVoucherIds.Count == 0)
            return;

        var vouchers = await _voucherService.GetByIdsAsync(eventItem.PromotionVoucherIds);
        var now = DateTime.UtcNow;
        var validVoucherIds = vouchers
            .Where(voucher =>
                voucher.IsActive &&
                voucher.IsPublic &&
                voucher.StartsAtUtc < voucher.EndsAtUtc &&
                voucher.EndsAtUtc > now &&
                (voucher.UsageLimit == null ||
                 voucher.UsedCount < voucher.UsageLimit.Value) &&
                IsValidVoucherDiscount(voucher) &&
                !string.IsNullOrWhiteSpace(voucher.Id))
            .Select(voucher => voucher.Id!)
            .ToHashSet(StringComparer.Ordinal);

        if (eventItem.PromotionVoucherIds.Any(id => !validVoucherIds.Contains(id)))
        {
            ModelState.AddModelError(
                nameof(eventItem.PromotionVoucherIds),
                "Chỉ có thể chọn voucher công khai, hợp lệ và còn lượt sử dụng.");
        }
    }

    private async Task ValidateHomepageBannersAsync(Event eventItem)
    {
        if (eventItem.HomepageBannerIds.Count == 0)
            return;

        var banners = await _bannerService.GetAllAsync();
        var validBannerIds = banners
            .Where(IsHomepageBanner)
            .Select(banner => banner.Id)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        if (eventItem.HomepageBannerIds.Any(id => !validBannerIds.Contains(id)))
        {
            ModelState.AddModelError(
                nameof(eventItem.HomepageBannerIds),
                "Chỉ có thể liên kết banner vị trí hero hoặc promo hiện có.");
        }
    }

    private async Task PopulateFormOptionsAsync(Event eventItem)
    {
        ViewBag.EventImageOptions = GetImageOptions(eventItem.ImageUrl);
        ViewBag.AvailableBooks = await _bookService.GetActiveAsync();
        var now = DateTime.UtcNow;
        ViewBag.AvailableVouchers = (await _voucherService.GetAllAsync())
            .Where(voucher =>
                voucher.IsActive &&
                voucher.IsPublic &&
                voucher.StartsAtUtc < voucher.EndsAtUtc &&
                voucher.EndsAtUtc > now &&
                (voucher.UsageLimit == null ||
                 voucher.UsedCount < voucher.UsageLimit.Value) &&
                IsValidVoucherDiscount(voucher))
            .OrderBy(voucher => voucher.DisplayOrder)
            .ThenBy(voucher => voucher.EndsAtUtc)
            .ToList();
        ViewBag.AvailableBanners = (await _bannerService.GetAllAsync())
            .Where(IsHomepageBanner)
            .ToList();
    }

    private static bool IsHomepageBanner(Banner banner) =>
        (banner.Position ?? string.Empty).Equals("hero", StringComparison.OrdinalIgnoreCase) ||
        (banner.Position ?? string.Empty).Equals("home", StringComparison.OrdinalIgnoreCase) ||
        (banner.Position ?? string.Empty).Equals("top", StringComparison.OrdinalIgnoreCase) ||
        (banner.Position ?? string.Empty).Equals("promo", StringComparison.OrdinalIgnoreCase);

    private static bool IsValidVoucherDiscount(Voucher voucher)
    {
        if (voucher.DiscountValue <= 0 ||
            voucher.MinimumOrderAmount < 0 ||
            voucher.PerUserLimit < 1 ||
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

    private static (DateTime Start, DateTime End) GetNext1212Dates()
    {
        var vietnamNow = DateTime.UtcNow.Add(VietnamUtcOffset);
        var year = vietnamNow.Month == 12 && vietnamNow.Day > 12
            ? vietnamNow.Year + 1
            : vietnamNow.Year;
        return (
            new DateTime(year, 12, 12, 0, 0, 0),
            new DateTime(year, 12, 12, 23, 59, 0));
    }

    private List<SelectListItem> GetImageOptions(string? currentImageUrl = null)
    {
        var imageDirectory = Path.Combine(_environment.WebRootPath, "images");
        var options = Directory.Exists(imageDirectory)
            ? Directory.EnumerateFiles(imageDirectory)
                .Where(path => new[] { ".jpg", ".jpeg", ".png", ".webp", ".gif" }
                    .Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .Select(path =>
                {
                    var fileName = Path.GetFileName(path);
                    return new SelectListItem(
                        fileName,
                        $"/images/{Uri.EscapeDataString(fileName)}");
                })
                .OrderBy(option => option.Text, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : new List<SelectListItem>();

        if (!string.IsNullOrWhiteSpace(currentImageUrl) &&
            options.All(option => !string.Equals(
                option.Value,
                currentImageUrl,
                StringComparison.OrdinalIgnoreCase)) &&
            IsAllowedImageUrl(currentImageUrl))
        {
            var fileName = Uri.UnescapeDataString(
                currentImageUrl[(currentImageUrl.LastIndexOf('/') + 1)..]);
            options.Insert(0, new SelectListItem(fileName, currentImageUrl));
        }

        return options;
    }

    private bool IsAllowedImageUrl(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl) ||
            !(imageUrl.StartsWith("/images/", StringComparison.Ordinal) ||
              imageUrl.StartsWith("/uploads/events/", StringComparison.Ordinal)))
        {
            return false;
        }

        var fileName = Uri.UnescapeDataString(
            imageUrl[(imageUrl.LastIndexOf('/') + 1)..]);
        if (string.IsNullOrWhiteSpace(fileName) ||
            fileName != Path.GetFileName(fileName))
        {
            return false;
        }

        var directory = imageUrl.StartsWith("/images/", StringComparison.Ordinal)
            ? "images"
            : Path.Combine("uploads", "events");
        var path = Path.Combine(_environment.WebRootPath, directory, fileName);
        return System.IO.File.Exists(path);
    }

    private static bool IsSafeUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return true;

        var url = value.Trim();
        if (url.StartsWith("/", StringComparison.Ordinal))
            return !url.StartsWith("//", StringComparison.Ordinal) &&
                   !url.Contains('\\');

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttps ||
                uri.Scheme == Uri.UriSchemeHttp);
    }

    private static bool IsChristmasTitle(string? title) =>
        title?.Contains("Giáng Sinh", StringComparison.OrdinalIgnoreCase) == true ||
        title?.Contains("Christmas", StringComparison.OrdinalIgnoreCase) == true;

    private static DateTime ToUtc(DateTime vietnamLocalDateTime)
    {
        var unspecified = DateTime.SpecifyKind(
            vietnamLocalDateTime,
            DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, VietnamUtcOffset).UtcDateTime;
    }

    private static DateTime ToVietnamLocal(DateTime utcDateTime)
    {
        var utc = DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc);
        return DateTime.SpecifyKind(
            utc.Add(VietnamUtcOffset),
            DateTimeKind.Unspecified);
    }

    private async Task<string?> UploadImageAsync(IFormFile file)
    {
        if (!await IsValidImageAsync(file))
            return null;

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var uploadFolder = Path.Combine(
            _environment.WebRootPath,
            "uploads",
            "events");
        Directory.CreateDirectory(uploadFolder);

        var fileName = $"{Guid.NewGuid():N}{extension}";
        var filePath = Path.Combine(uploadFolder, fileName);
        await using (var stream = new FileStream(
                         filePath,
                         FileMode.CreateNew,
                         FileAccess.Write,
                         FileShare.None))
        {
            await file.CopyToAsync(stream);
        }

        return $"/uploads/events/{fileName}";
    }

    private static async Task<bool> IsValidImageAsync(IFormFile file)
    {
        if (file.Length <= 0 || file.Length > MaxImageSizeBytes)
            return false;

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var expectedContentType = extension switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => null
        };
        if (expectedContentType == null ||
            !string.Equals(
                file.ContentType,
                expectedContentType,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var header = new byte[12];
        await using var stream = file.OpenReadStream();
        var bytesRead = await stream.ReadAsync(header.AsMemory());

        return extension switch
        {
            ".jpg" or ".jpeg" =>
                bytesRead >= 3 &&
                header[0] == 0xFF &&
                header[1] == 0xD8 &&
                header[2] == 0xFF,
            ".png" =>
                bytesRead >= 8 &&
                header.AsSpan(0, 8).SequenceEqual(
                    new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            ".webp" =>
                bytesRead >= 12 &&
                header.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                header.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            _ => false
        };
    }

    private void DeleteImage(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl) ||
            !imageUrl.StartsWith("/uploads/events/", StringComparison.Ordinal))
        {
            return;
        }

        var fileName = Path.GetFileName(imageUrl);
        if (string.IsNullOrWhiteSpace(fileName))
            return;

        var filePath = Path.Combine(
            _environment.WebRootPath,
            "uploads",
            "events",
            fileName);
        if (System.IO.File.Exists(filePath))
            System.IO.File.Delete(filePath);
    }
}
