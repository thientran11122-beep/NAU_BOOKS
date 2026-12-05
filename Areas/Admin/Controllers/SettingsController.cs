using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Areas.Admin.Models;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public sealed class SettingsController : Controller
    {
        private const long MaxImageSize = 2 * 1024 * 1024;
        private const string UploadFolderName = "uploads/settings";

        private readonly SiteSettingsService _settingsService;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<SettingsController> _logger;

        public SettingsController(
            SiteSettingsService settingsService,
            IWebHostEnvironment environment,
            ILogger<SettingsController> logger)
        {
            _settingsService = settingsService;
            _environment = environment;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var settings = await _settingsService.GetAsync();

            return View(ToViewModel(settings));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(5 * 1024 * 1024)]
        public async Task<IActionResult> Index(SiteSettingsEditViewModel model)
        {
            var currentSettings = await _settingsService.GetAsync();
            model.LogoUrl = currentSettings?.LogoUrl ?? string.Empty;
            model.FaviconUrl = currentSettings?.FaviconUrl ?? string.Empty;

            ValidateSocialUrl(model.FacebookUrl, nameof(model.FacebookUrl));
            ValidateSocialUrl(model.ZaloUrl, nameof(model.ZaloUrl));
            ValidateSocialUrl(model.TikTokUrl, nameof(model.TikTokUrl));
            ValidateBankTransferSettings(model);

            if (model.LogoFile is { Length: > 0 } &&
                !await IsValidImageAsync(model.LogoFile, isFavicon: false))
            {
                ModelState.AddModelError(
                    nameof(model.LogoFile),
                    "Logo phải là ảnh PNG, JPG hoặc WEBP hợp lệ, dung lượng tối đa 2 MB."
                );
            }

            if (model.FaviconFile is { Length: > 0 } &&
                !await IsValidImageAsync(model.FaviconFile, isFavicon: true))
            {
                ModelState.AddModelError(
                    nameof(model.FaviconFile),
                    "Favicon phải là ảnh ICO, PNG hoặc WEBP hợp lệ, dung lượng tối đa 2 MB."
                );
            }

            if (!ModelState.IsValid)
                return View(model);

            string? newLogoUrl = null;
            string? newFaviconUrl = null;
            SiteSettings? settingsToSave = null;

            try
            {
                if (model.LogoFile is { Length: > 0 })
                    newLogoUrl = await SaveImageAsync(model.LogoFile);

                if (model.FaviconFile is { Length: > 0 })
                    newFaviconUrl = await SaveImageAsync(model.FaviconFile);

                settingsToSave = new SiteSettings
                {
                    WebsiteName = model.WebsiteName.Trim(),
                    Slogan = model.Slogan.Trim(),
                    Description = model.Description.Trim(),
                    Hotline = model.Hotline.Trim(),
                    Email = model.Email.Trim(),
                    Address = model.Address.Trim(),
                    WorkingHours = model.WorkingHours.Trim(),
                    FacebookUrl = model.FacebookUrl.Trim(),
                    ZaloUrl = model.ZaloUrl.Trim(),
                    TikTokUrl = model.TikTokUrl.Trim(),
                    FooterText = model.FooterText.Trim(),
                    ShippingFee = model.ShippingFee,
                    MinimumOrderValue = model.MinimumOrderValue,
                    MaintenanceMode = model.MaintenanceMode,
                    CashOnDeliveryEnabled = currentSettings?.CashOnDeliveryEnabled ?? true,
                    BankTransferEnabled = model.BankTransferEnabled,
                    BankName = model.BankName.Trim(),
                    BankCode = currentSettings?.BankCode ?? "MB",
                    BankBin = model.BankBin.Trim(),
                    BankAccountNumber = model.BankAccountNumber.Trim(),
                    BankAccountName = model.BankAccountName.Trim(),
                    BankTransferContentTemplate = model.BankTransferContentTemplate.Trim(),
                    VietQrUseOfficialApi = currentSettings?.VietQrUseOfficialApi ?? true,
                    MoMoEnabled = currentSettings?.MoMoEnabled ?? false,
                    MoMoQrImageUrl = currentSettings?.MoMoQrImageUrl ?? string.Empty,
                    MoMoRecipientName = currentSettings?.MoMoRecipientName ?? "TRAN VAN THIEN",
                    ZaloPayEnabled = currentSettings?.ZaloPayEnabled ?? false,
                    ZaloPayQrImageUrl = currentSettings?.ZaloPayQrImageUrl ?? string.Empty,
                    ZaloPayRecipientName = currentSettings?.ZaloPayRecipientName ?? "TRAN VAN THIEN",
                    LogoUrl = newLogoUrl ?? currentSettings?.LogoUrl ?? string.Empty,
                    FaviconUrl = newFaviconUrl ?? currentSettings?.FaviconUrl ?? string.Empty
                };

                await _settingsService.SaveAsync(settingsToSave);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Could not save site settings to MongoDB."
                );

                SiteSettings? persistedSettings;

                try
                {
                    persistedSettings = await _settingsService
                        .GetFromDatabaseAsync();
                }
                catch (Exception verificationException)
                {
                    _logger.LogCritical(
                        verificationException,
                        "Could not verify whether site settings were persisted."
                    );
                    ModelState.AddModelError(
                        string.Empty,
                        "Không xác định được cài đặt đã được lưu hay chưa. Vui lòng tải lại trang trước khi thử lại."
                    );
                    return View(model);
                }

                if (settingsToSave != null &&
                    persistedSettings != null &&
                    MatchesSavedSettings(persistedSettings, settingsToSave))
                {
                    _settingsService.RefreshCache(persistedSettings);
                }
                else
                {
                    DeleteUploadedImage(newLogoUrl);
                    DeleteUploadedImage(newFaviconUrl);

                    ModelState.AddModelError(
                        string.Empty,
                        "Không thể lưu cài đặt vào MongoDB. Vui lòng thử lại."
                    );
                    return View(model);
                }
            }

            if (newLogoUrl != null)
                DeleteUploadedImage(currentSettings?.LogoUrl);

            if (newFaviconUrl != null)
                DeleteUploadedImage(currentSettings?.FaviconUrl);

            TempData["Success"] = "Đã lưu cài đặt website thành công.";
            return RedirectToAction(nameof(Index));
        }

        private static SiteSettingsEditViewModel ToViewModel(
            SiteSettings? settings)
        {
            if (settings == null)
            {
                return new SiteSettingsEditViewModel
                {
                    WebsiteName = "NAU BOOKS",
                    Slogan = "NAU BOOKS - Tri thức lan tỏa."
                };
            }

            return new SiteSettingsEditViewModel
            {
                WebsiteName = settings.WebsiteName,
                Slogan = settings.Slogan,
                Description = settings.Description,
                Hotline = settings.Hotline,
                Email = settings.Email,
                Address = settings.Address,
                WorkingHours = settings.WorkingHours,
                FacebookUrl = settings.FacebookUrl,
                ZaloUrl = settings.ZaloUrl,
                TikTokUrl = settings.TikTokUrl,
                FooterText = settings.FooterText,
                ShippingFee = settings.ShippingFee,
                MinimumOrderValue = settings.MinimumOrderValue,
                MaintenanceMode = settings.MaintenanceMode,
                BankTransferEnabled = settings.BankTransferEnabled,
                BankName = settings.BankName,
                BankBin = settings.BankBin,
                BankAccountNumber = settings.BankAccountNumber,
                BankAccountName = settings.BankAccountName,
                BankTransferContentTemplate = string.IsNullOrWhiteSpace(settings.BankTransferContentTemplate)
                    ? "NAUBOOKS {OrderCode}"
                    : settings.BankTransferContentTemplate,
                LogoUrl = settings.LogoUrl,
                FaviconUrl = settings.FaviconUrl
            };
        }

        private void ValidateSocialUrl(string? value, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps)
            {
                ModelState.AddModelError(
                    fieldName,
                    "Chỉ chấp nhận liên kết HTTPS."
                );
            }
        }

        private void ValidateBankTransferSettings(SiteSettingsEditViewModel model)
        {
            if (!model.BankTransferEnabled)
                return;

            if (string.IsNullOrWhiteSpace(model.BankName))
                ModelState.AddModelError(nameof(model.BankName), "Vui lòng nhập tên ngân hàng.");

            if (!System.Text.RegularExpressions.Regex.IsMatch(model.BankBin ?? string.Empty, @"^\d{6}$"))
                ModelState.AddModelError(nameof(model.BankBin), "Mã BIN ngân hàng phải gồm 6 chữ số.");

            if (!System.Text.RegularExpressions.Regex.IsMatch(
                    model.BankAccountNumber ?? string.Empty,
                    @"^[A-Za-z0-9-]{5,30}$"))
            {
                ModelState.AddModelError(
                    nameof(model.BankAccountNumber),
                    "Số tài khoản phải gồm 5–30 ký tự chữ, số hoặc dấu gạch ngang.");
            }

            if (string.IsNullOrWhiteSpace(model.BankAccountName))
                ModelState.AddModelError(nameof(model.BankAccountName), "Vui lòng nhập tên chủ tài khoản.");

            if (string.IsNullOrWhiteSpace(model.BankTransferContentTemplate) ||
                !model.BankTransferContentTemplate.Contains(
                    "{OrderCode}",
                    StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(
                    nameof(model.BankTransferContentTemplate),
                    "Nội dung chuyển khoản phải có mã {OrderCode} để nhận diện đơn hàng.");
            }
            else
            {
                var sampleContent = model.BankTransferContentTemplate
                    .Replace(
                        "{OrderCode}",
                        new string('A', 32),
                        StringComparison.OrdinalIgnoreCase)
                    .Trim();
                if (!System.Text.RegularExpressions.Regex.IsMatch(
                        sampleContent,
                        @"^[\p{L}\p{N} _.-]{1,50}$"))
                {
                    ModelState.AddModelError(
                        nameof(model.BankTransferContentTemplate),
                        "Nội dung chuyển khoản sau khi thêm mã đơn phải gồm tối đa 50 ký tự hợp lệ.");
                }
            }
        }

        private static bool MatchesSavedSettings(
            SiteSettings persisted,
            SiteSettings expected)
        {
            return persisted.UpdatedAt == expected.UpdatedAt &&
                   persisted.WebsiteName == expected.WebsiteName &&
                   persisted.Slogan == expected.Slogan &&
                   persisted.LogoUrl == expected.LogoUrl &&
                   persisted.FaviconUrl == expected.FaviconUrl &&
                   persisted.Description == expected.Description &&
                   persisted.Hotline == expected.Hotline &&
                   persisted.Email == expected.Email &&
                   persisted.Address == expected.Address &&
                   persisted.WorkingHours == expected.WorkingHours &&
                   persisted.FacebookUrl == expected.FacebookUrl &&
                   persisted.ZaloUrl == expected.ZaloUrl &&
                   persisted.TikTokUrl == expected.TikTokUrl &&
                   persisted.FooterText == expected.FooterText &&
                   persisted.ShippingFee == expected.ShippingFee &&
                   persisted.MinimumOrderValue == expected.MinimumOrderValue &&
                   persisted.MaintenanceMode == expected.MaintenanceMode &&
                   persisted.CashOnDeliveryEnabled == expected.CashOnDeliveryEnabled &&
                   persisted.BankTransferEnabled == expected.BankTransferEnabled &&
                   persisted.BankName == expected.BankName &&
                   persisted.BankCode == expected.BankCode &&
                   persisted.BankBin == expected.BankBin &&
                   persisted.BankAccountNumber == expected.BankAccountNumber &&
                   persisted.BankAccountName == expected.BankAccountName &&
                   persisted.BankTransferContentTemplate == expected.BankTransferContentTemplate &&
                   persisted.VietQrUseOfficialApi == expected.VietQrUseOfficialApi &&
                   persisted.MoMoEnabled == expected.MoMoEnabled &&
                   persisted.MoMoQrImageUrl == expected.MoMoQrImageUrl &&
                   persisted.MoMoRecipientName == expected.MoMoRecipientName &&
                   persisted.ZaloPayEnabled == expected.ZaloPayEnabled &&
                   persisted.ZaloPayQrImageUrl == expected.ZaloPayQrImageUrl &&
                   persisted.ZaloPayRecipientName == expected.ZaloPayRecipientName;
        }

        private static async Task<bool> IsValidImageAsync(
            IFormFile file,
            bool isFavicon)
        {
            if (file.Length <= 0 || file.Length > MaxImageSize)
                return false;

            var extension = Path.GetExtension(file.FileName)
                .ToLowerInvariant();

            var allowedExtensions = isFavicon
                ? new[] { ".ico", ".png", ".webp" }
                : new[] { ".jpg", ".jpeg", ".png", ".webp" };

            if (!allowedExtensions.Contains(extension))
                return false;

            var header = new byte[12];
            await using var stream = file.OpenReadStream();
            var bytesRead = await stream.ReadAsync(header);

            var isPng = bytesRead >= 8 &&
                header.AsSpan(0, 8).SequenceEqual(
                    new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var isJpeg = bytesRead >= 3 &&
                header[0] == 0xFF &&
                header[1] == 0xD8 &&
                header[2] == 0xFF;
            var isWebp = bytesRead >= 12 &&
                header.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                header.AsSpan(8, 4).SequenceEqual("WEBP"u8);
            var isIco = bytesRead >= 4 &&
                header[0] == 0 &&
                header[1] == 0 &&
                header[2] == 1 &&
                header[3] == 0;

            return extension switch
            {
                ".jpg" or ".jpeg" => isJpeg,
                ".png" => isPng,
                ".webp" => isWebp,
                ".ico" => isFavicon && isIco,
                _ => false
            };
        }

        private async Task<string> SaveImageAsync(IFormFile file)
        {
            var webRoot = _environment.WebRootPath;

            if (string.IsNullOrWhiteSpace(webRoot))
                throw new InvalidOperationException("WebRootPath is not configured.");

            var folder = Path.Combine(
                webRoot,
                "uploads",
                "settings"
            );
            Directory.CreateDirectory(folder);

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            var fileName = $"{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}{extension}";
            var path = Path.Combine(folder, fileName);

            try
            {
                await using var output = new FileStream(
                    path,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None
                );

                await file.CopyToAsync(output);
            }
            catch
            {
                DeleteUploadedImage($"/{UploadFolderName}/{fileName}");
                throw;
            }

            return $"/{UploadFolderName}/{fileName}";
        }

        private void DeleteUploadedImage(string? imageUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl) ||
                !imageUrl.StartsWith(
                    $"/{UploadFolderName}/",
                    StringComparison.Ordinal))
            {
                return;
            }

            var fileName = Path.GetFileName(imageUrl);
            if (string.IsNullOrWhiteSpace(fileName) ||
                string.IsNullOrWhiteSpace(_environment.WebRootPath))
            {
                return;
            }

            var path = Path.Combine(
                _environment.WebRootPath,
                "uploads",
                "settings",
                fileName
            );

            try
            {
                if (System.IO.File.Exists(path))
                    System.IO.File.Delete(path);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Could not remove unused site settings image {ImageUrl}.",
                    imageUrl
                );
            }
        }
    }
}
