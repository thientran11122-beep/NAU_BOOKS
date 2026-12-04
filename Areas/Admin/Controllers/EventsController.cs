using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<EventsController> _logger;

    public EventsController(
        EventService eventService,
        IWebHostEnvironment environment,
        ILogger<EventsController> logger)
    {
        _eventService = eventService;
        _environment = environment;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return View(await _eventService.GetAllAsync());
    }

    [HttpGet]
    public IActionResult Create()
    {
        var vietnamNow = DateTime.SpecifyKind(
            DateTime.UtcNow.Add(VietnamUtcOffset),
            DateTimeKind.Unspecified);
        var model = new Event
        {
            Title = "GIÁNG SINH AN LÀNH – CÙNG NAU BOOKS",
            Slug = "christmas",
            StartDate = new DateTime(vietnamNow.Year, 12, 1, 0, 0, 0),
            EndDate = new DateTime(vietnamNow.Year, 12, 25, 0, 0, 0),
            IsActive = true
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Event eventItem, IFormFile? imageFile)
    {
        NormalizeAndValidate(eventItem);
        if (imageFile == null || imageFile.Length == 0)
            ModelState.AddModelError(nameof(imageFile), "Vui lòng chọn ảnh banner sự kiện.");

        if (!ModelState.IsValid)
            return View(eventItem);

        string? uploadedImageUrl = null;
        try
        {
            uploadedImageUrl = await UploadImageAsync(imageFile!);
            if (uploadedImageUrl == null)
            {
                ModelState.AddModelError(
                    nameof(imageFile),
                    "Ảnh không hợp lệ. Chỉ chấp nhận JPG, PNG hoặc WEBP dưới 5 MB.");
                return View(eventItem);
            }

            eventItem.StartDate = ToUtc(eventItem.StartDate);
            eventItem.EndDate = ToUtc(eventItem.EndDate);
            eventItem.ImageUrl = uploadedImageUrl;
            await _eventService.CreateAsync(eventItem);

            TempData["Success"] = "Đã tạo sự kiện.";
            return RedirectToAction(nameof(Index));
        }
        catch (IOException ex)
        {
            DeleteImage(uploadedImageUrl);
            _logger.LogError(ex, "Không thể lưu ảnh cho sự kiện {EventTitle}.", eventItem.Title);
            ModelState.AddModelError(string.Empty, "Không thể lưu ảnh sự kiện. Vui lòng thử lại.");
            return View(eventItem);
        }
        catch (MongoException ex)
        {
            DeleteImage(uploadedImageUrl);
            _logger.LogError(ex, "Không thể lưu sự kiện {EventTitle} vào MongoDB.", eventItem.Title);
            ModelState.AddModelError(string.Empty, "Không thể lưu sự kiện vào hệ thống. Vui lòng thử lại.");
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
        if (!ModelState.IsValid)
        {
            eventItem.ImageUrl = existingEvent.ImageUrl;
            return View(eventItem);
        }

        eventItem.Id = existingEvent.Id;
        eventItem.CreatedAt = existingEvent.CreatedAt;
        eventItem.ImageUrl = existingEvent.ImageUrl;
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
            return View(eventItem);
        }
        catch (MongoException ex)
        {
            DeleteImage(uploadedImageUrl);
            _logger.LogError(ex, "Không thể cập nhật sự kiện {EventId} trong MongoDB.", id);
            ModelState.AddModelError(string.Empty, "Không thể cập nhật sự kiện. Vui lòng thử lại.");
            eventItem.ImageUrl = previousImageUrl;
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

        if (string.IsNullOrWhiteSpace(eventItem.Slug) ||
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

        if (!IsSafeUrl(eventItem.RegistrationUrl))
            ModelState.AddModelError(
                nameof(eventItem.RegistrationUrl),
                "Liên kết chỉ được dùng URL nội bộ hoặc HTTP/HTTPS.");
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
