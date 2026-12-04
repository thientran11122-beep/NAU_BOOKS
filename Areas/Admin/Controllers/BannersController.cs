using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class BannersController : Controller
    {
        private const long MaxFileSize = 5 * 1024 * 1024;
        private const int MaxRequestSize = 16 * 1024 * 1024;

        private static readonly string[] AllowedExtensions =
        {
            ".jpg", ".jpeg", ".png", ".webp"
        };

        private static readonly string[] AllowedPositions =
        {
            "hero", "promo", "middle", "footer", "topbar",
            "Home", "Top", "Middle", "Bottom", "Promo"
        };

        private readonly BannerService _bannerService;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<BannersController> _logger;

        public BannersController(
            BannerService bannerService,
            IWebHostEnvironment environment,
            ILogger<BannersController> logger)
        {
            _bannerService = bannerService;
            _environment = environment;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            string? keyword,
            string? position,
            string? status)
        {
            var banners = await _bannerService.GetAllAsync();

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var safeKeyword = Regex.Escape(keyword.Trim());
                banners = banners
                    .Where(banner =>
                        Regex.IsMatch(
                            banner.Title ?? string.Empty,
                            safeKeyword,
                            RegexOptions.IgnoreCase,
                            TimeSpan.FromMilliseconds(100)
                        ))
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(position) &&
                AllowedPositions.Contains(position, StringComparer.OrdinalIgnoreCase))
            {
                banners = banners
                    .Where(banner => string.Equals(
                        banner.Position,
                        position,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (string.Equals(status, "active", StringComparison.OrdinalIgnoreCase))
                banners = banners.Where(banner => banner.IsActive).ToList();
            else if (string.Equals(status, "inactive", StringComparison.OrdinalIgnoreCase))
                banners = banners.Where(banner => !banner.IsActive).ToList();

            ViewBag.Keyword = keyword;
            ViewBag.SelectedPosition = position;
            ViewBag.SelectedStatus = status;
            return View(banners);
        }

        [HttpGet]
        public IActionResult Create()
        {
            return View(new Banner());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(MaxRequestSize)]
        public async Task<IActionResult> Create(
            Banner model,
            IFormFile? imageFile,
            IFormFile? mobileImageFile)
        {
            ValidateBanner(model);

            if (imageFile == null || imageFile.Length == 0)
            {
                ModelState.AddModelError(
                    "imageFile",
                    "Vui lòng chọn ảnh banner chính."
                );
            }
            else if (!await IsValidImageAsync(imageFile))
            {
                ModelState.AddModelError(
                    "imageFile",
                    "Ảnh phải đúng định dạng JPG, JPEG, PNG hoặc WEBP và không vượt quá 5 MB."
                );
            }

            if (mobileImageFile is { Length: > 0 } &&
                !await IsValidImageAsync(mobileImageFile))
            {
                ModelState.AddModelError(
                    "mobileImageFile",
                    "Ảnh điện thoại phải đúng định dạng JPG, JPEG, PNG hoặc WEBP và không vượt quá 5 MB."
                );
            }

            if (!ModelState.IsValid)
            {
                LogModelStateErrors("thêm");
                return View(model);
            }

            string? imageUrl = null;
            string? mobileImageUrl = null;

            try
            {
                imageUrl = await SaveImageAsync(imageFile!);
                if (mobileImageFile is { Length: > 0 })
                    mobileImageUrl = await SaveImageAsync(mobileImageFile);

                model.Id = ObjectId.GenerateNewId().ToString();
                model.Title = model.Title.Trim();
                model.Description = model.Description?.Trim() ?? string.Empty;
                model.LinkUrl = model.LinkUrl?.Trim() ?? string.Empty;
                model.Position = NormalizePosition(model.Position);
                model.ImageUrl = imageUrl;
                model.MobileImageUrl = mobileImageUrl ?? string.Empty;

                await _bannerService.CreateAsync(model);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Không thể tạo banner {BannerId} ({Title}).",
                    model.Id,
                    model.Title
                );

                if (model.Id != null)
                {
                    try
                    {
                        var persisted = await _bannerService.GetByIdAsync(model.Id);
                        if (persisted != null &&
                            persisted.ImageUrl == imageUrl &&
                            persisted.MobileImageUrl == (mobileImageUrl ?? string.Empty))
                        {
                            TempData["Success"] = "Thêm banner thành công.";
                            return RedirectToAction(nameof(Index));
                        }
                    }
                    catch (Exception verifyException)
                    {
                        _logger.LogCritical(
                            verifyException,
                            "Không thể xác minh trạng thái tạo banner {BannerId}; giữ lại ảnh để tránh mất ảnh đang được tham chiếu.",
                            model.Id
                        );
                        ModelState.AddModelError(
                            string.Empty,
                            "Không xác định được banner đã lưu hay chưa. Vui lòng kiểm tra danh sách trước khi thử lại."
                        );
                        return View(model);
                    }
                }

                DeleteImage(imageUrl);
                DeleteImage(mobileImageUrl);
                ModelState.AddModelError(
                    string.Empty,
                    "Không thể lưu banner. Vui lòng kiểm tra quyền ghi thư mục uploads/banners và kết nối MongoDB."
                );
                return View(model);
            }

            TempData["Success"] = "Thêm banner thành công.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(string id)
        {
            var banner = await _bannerService.GetByIdAsync(id);
            return banner == null ? NotFound() : View(banner);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(MaxRequestSize)]
        public async Task<IActionResult> Edit(
            string id,
            Banner model,
            IFormFile? imageFile,
            IFormFile? mobileImageFile)
        {
            if (!ObjectId.TryParse(id, out _))
                return NotFound();

            var existing = await _bannerService.GetByIdAsync(id);
            if (existing == null)
                return NotFound();

            ValidateBanner(model);

            if (imageFile is { Length: > 0 } &&
                !await IsValidImageAsync(imageFile))
            {
                ModelState.AddModelError(
                    "imageFile",
                    "Ảnh phải đúng định dạng JPG, JPEG, PNG hoặc WEBP và không vượt quá 5 MB."
                );
            }

            if (mobileImageFile is { Length: > 0 } &&
                !await IsValidImageAsync(mobileImageFile))
            {
                ModelState.AddModelError(
                    "mobileImageFile",
                    "Ảnh điện thoại phải đúng định dạng JPG, JPEG, PNG hoặc WEBP và không vượt quá 5 MB."
                );
            }

            if (!ModelState.IsValid)
            {
                LogModelStateErrors("sửa");
                model.Id = id;
                model.ImageUrl = existing.ImageUrl;
                model.MobileImageUrl = existing.MobileImageUrl;
                return View(model);
            }

            var oldImageUrl = existing.ImageUrl;
            var oldMobileImageUrl = existing.MobileImageUrl;
            existing.Title = model.Title.Trim();
            existing.Description = model.Description?.Trim() ?? string.Empty;
            existing.LinkUrl = model.LinkUrl?.Trim() ?? string.Empty;
            existing.Position = NormalizePosition(model.Position);
            existing.SortOrder = model.SortOrder;
            existing.IsActive = model.IsActive;
            existing.StartDate = model.StartDate;
            existing.EndDate = model.EndDate;

            string? newImageUrl = null;
            string? newMobileImageUrl = null;

            try
            {
                if (imageFile is { Length: > 0 })
                {
                    newImageUrl = await SaveImageAsync(imageFile);
                    existing.ImageUrl = newImageUrl;
                }

                if (mobileImageFile is { Length: > 0 })
                {
                    newMobileImageUrl = await SaveImageAsync(mobileImageFile);
                    existing.MobileImageUrl = newMobileImageUrl;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Không thể lưu ảnh khi sửa banner {BannerId}.",
                    id
                );
                DeleteImage(newImageUrl);
                DeleteImage(newMobileImageUrl);
                model.Id = id;
                model.ImageUrl = oldImageUrl;
                model.MobileImageUrl = oldMobileImageUrl;
                ModelState.AddModelError(
                    string.Empty,
                    "Không thể lưu ảnh banner. Vui lòng kiểm tra quyền ghi thư mục uploads/banners."
                );
                return View(model);
            }

            var success = false;

            try
            {
                success = await _bannerService.UpdateAsync(existing);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể cập nhật banner {BannerId}.", id);

                try
                {
                    var persisted = await _bannerService.GetByIdAsync(id);
                    success = persisted != null &&
                              BannerMatches(persisted, existing);
                }
                catch (Exception verifyException)
                {
                    _logger.LogCritical(
                        verifyException,
                        "Không thể xác minh cập nhật banner {BannerId}; giữ lại ảnh mới nếu có.",
                        id
                    );
                    TempData["Error"] =
                        "Không xác định được banner đã cập nhật hay chưa. Vui lòng tải lại danh sách trước khi thử lại.";
                    return RedirectToAction(nameof(Index));
                }
            }

            if (!success)
            {
                DeleteImage(newImageUrl);
                DeleteImage(newMobileImageUrl);
                TempData["Error"] = "Không thể cập nhật banner.";
                return RedirectToAction(nameof(Index));
            }

            if (newImageUrl != null)
                DeleteImage(oldImageUrl);

            if (newMobileImageUrl != null)
                DeleteImage(oldMobileImageUrl);

            TempData["Success"] = "Cập nhật banner thành công.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleStatus(string id)
        {
            var success = await _bannerService.ToggleStatusAsync(id);
            TempData[success ? "Success" : "Error"] = success
                ? "Đã thay đổi trạng thái banner."
                : "Không tìm thấy banner.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            var banner = await _bannerService.GetByIdAsync(id);
            if (banner == null)
                return NotFound();

            bool success;

            try
            {
                success = await _bannerService.DeleteAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể xóa banner {BannerId}.", id);

                try
                {
                    success = await _bannerService.GetByIdAsync(id) == null;
                }
                catch (Exception verifyException)
                {
                    _logger.LogCritical(
                        verifyException,
                        "Không thể xác minh trạng thái xóa banner {BannerId}.",
                        id
                    );
                    TempData["Error"] =
                        "Không xác định được banner đã xóa hay chưa. Vui lòng tải lại danh sách.";
                    return RedirectToAction(nameof(Index));
                }
            }

            if (success)
            {
                DeleteImage(banner.ImageUrl);
                DeleteImage(banner.MobileImageUrl);
                TempData["Success"] = "Đã xóa banner thành công.";
            }
            else
            {
                TempData["Error"] = "Không thể xóa banner.";
            }

            return RedirectToAction(nameof(Index));
        }

        private void ValidateBanner(Banner model)
        {
            if (string.IsNullOrWhiteSpace(model.Title))
                ModelState.AddModelError(nameof(model.Title), "Vui lòng nhập tiêu đề banner.");
            else if (model.Title.Trim().Length > 150)
                ModelState.AddModelError(nameof(model.Title), "Tiêu đề tối đa 150 ký tự.");

            if (string.IsNullOrWhiteSpace(model.Position) ||
                !AllowedPositions.Contains(model.Position, StringComparer.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(nameof(model.Position), "Vị trí banner không hợp lệ.");
            }

            if (model.SortOrder < 0)
                ModelState.AddModelError(nameof(model.SortOrder), "Thứ tự không được âm.");

            if (model.StartDate.HasValue &&
                model.EndDate.HasValue &&
                model.StartDate.Value > model.EndDate.Value)
            {
                ModelState.AddModelError(
                    nameof(model.EndDate),
                    "Ngày kết thúc phải sau ngày bắt đầu."
                );
            }

            if (!IsSafeLink(model.LinkUrl))
                ModelState.AddModelError(
                    nameof(model.LinkUrl),
                    "Đường dẫn phải là URL http/https hoặc đường dẫn nội bộ hợp lệ."
                );
        }

        private static bool IsSafeLink(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return true;

            var link = value.Trim();
            if (link.StartsWith("/", StringComparison.Ordinal))
                return !link.StartsWith("//", StringComparison.Ordinal) &&
                       !link.Contains('\\');

            if (link.StartsWith("#", StringComparison.Ordinal))
                return true;

            return Uri.TryCreate(link, UriKind.Absolute, out var uri) &&
                   (uri.Scheme == Uri.UriSchemeHttps ||
                    uri.Scheme == Uri.UriSchemeHttp);
        }

        private static string NormalizePosition(string position)
        {
            return position.ToLowerInvariant() switch
            {
                    "hero" => "hero",
                    "promo" => "promo",
                    "middle" => "middle",
                    "footer" => "footer",
                    "topbar" => "topbar",
                    "home" => "Home",
                    "top" => "Top",
                    "bottom" => "Bottom",
                    _ => "Promo"
            };
        }

        private static bool BannerMatches(Banner left, Banner right)
        {
            return left.Id == right.Id &&
                   left.Title == right.Title &&
                   left.Description == right.Description &&
                   left.LinkUrl == right.LinkUrl &&
                   left.Position == right.Position &&
                   left.SortOrder == right.SortOrder &&
                   left.IsActive == right.IsActive &&
                   left.StartDate == right.StartDate &&
                   left.EndDate == right.EndDate &&
                   left.ImageUrl == right.ImageUrl &&
                   left.MobileImageUrl == right.MobileImageUrl;
        }

        private static async Task<bool> IsValidImageAsync(IFormFile file)
        {
            if (file.Length <= 0 || file.Length > MaxFileSize)
                return false;

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedExtensions.Contains(extension))
                return false;

            var mimeType = file.ContentType
                .Split(';', 2)[0]
                .Trim()
                .ToLowerInvariant();

            var expectedMimeTypes = extension switch
            {
                ".jpg" or ".jpeg" => new[] { "image/jpeg", "image/pjpeg" },
                ".png" => new[] { "image/png" },
                ".webp" => new[] { "image/webp" },
                _ => Array.Empty<string>()
            };

            if (!expectedMimeTypes.Contains(mimeType, StringComparer.Ordinal))
                return false;

            var header = new byte[12];
            await using var stream = file.OpenReadStream();
            var bytesRead = await stream.ReadAsync(header);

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
                        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
                ".webp" =>
                    bytesRead >= 12 &&
                    header.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                    header.AsSpan(8, 4).SequenceEqual("WEBP"u8),
                _ => false
            };
        }

        private async Task<string> SaveImageAsync(IFormFile file)
        {
            if (string.IsNullOrWhiteSpace(_environment.WebRootPath))
                throw new InvalidOperationException("Không xác định được WebRootPath.");

            var folder = Path.Combine(
                _environment.WebRootPath,
                "uploads",
                "banners"
            );
            Directory.CreateDirectory(folder);

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            var fileName = $"{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}{extension}";
            var filePath = Path.Combine(folder, fileName);

            try
            {
                await using var stream = new FileStream(
                    filePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None
                );
                await file.CopyToAsync(stream);
            }
            catch
            {
                DeleteImage($"/uploads/banners/{fileName}");
                throw;
            }

            return $"/uploads/banners/{fileName}";
        }

        private void LogModelStateErrors(string operation)
        {
            var errors = ModelState
                .Where(entry => entry.Value?.Errors.Count > 0)
                .SelectMany(entry => entry.Value!.Errors.Select(error =>
                    $"{entry.Key}: {error.ErrorMessage}"));

            _logger.LogWarning(
                "ModelState không hợp lệ khi {Operation} banner. Lỗi: {ValidationErrors}",
                operation,
                string.Join("; ", errors)
            );
        }

        private void DeleteImage(string? imageUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl) ||
                string.IsNullOrWhiteSpace(_environment.WebRootPath))
            {
                return;
            }

            try
            {
                var normalizedUrl = imageUrl.Replace('\\', '/');
                const string uploadPrefix = "/uploads/banners/";
                if (!normalizedUrl.StartsWith(
                        uploadPrefix,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var webRoot = Path.GetFullPath(_environment.WebRootPath);
                var uploadRoot = Path.GetFullPath(
                    Path.Combine(webRoot, "uploads", "banners")
                ) + Path.DirectorySeparatorChar;
                var relativePath = normalizedUrl.TrimStart('/')
                    .Replace('/', Path.DirectorySeparatorChar);
                var fullPath = Path.GetFullPath(Path.Combine(webRoot, relativePath));

                if (!fullPath.StartsWith(
                        uploadRoot,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Không thể xóa file banner {ImageUrl}.",
                    imageUrl
                );
            }
        }
    }
}
