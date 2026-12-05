using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Areas.Admin.Models;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public sealed class PaymentsController : Controller
{
    private const long MaximumQrUploadBytes = 2 * 1024 * 1024;
    private const string PaymentUploadFolder = "uploads/payment-methods";
    private readonly IMongoCollection<Order> _orders;
    private readonly OrderPaymentService _paymentService;
    private readonly MembershipService _membershipService;
    private readonly SiteSettingsService _settingsService;
    private readonly VietQrPaymentService _vietQrPaymentService;
    private readonly MoMoPaymentService _moMoPaymentService;
    private readonly ZaloPayPaymentService _zaloPayPaymentService;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<PaymentsController> _logger;

    public PaymentsController(
        MongoDbService mongoDbService,
        OrderPaymentService paymentService,
        MembershipService membershipService,
        SiteSettingsService settingsService,
        VietQrPaymentService vietQrPaymentService,
        MoMoPaymentService moMoPaymentService,
        ZaloPayPaymentService zaloPayPaymentService,
        IWebHostEnvironment environment,
        ILogger<PaymentsController> logger)
    {
        _orders = mongoDbService.Database.GetCollection<Order>("orders");
        _paymentService = paymentService;
        _membershipService = membershipService;
        _settingsService = settingsService;
        _vietQrPaymentService = vietQrPaymentService;
        _moMoPaymentService = moMoPaymentService;
        _zaloPayPaymentService = zaloPayPaymentService;
        _environment = environment;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Configuration()
    {
        var settings = await _settingsService.GetAsync();
        return View(ToPaymentMethodsViewModel(settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> Configuration(PaymentMethodsEditViewModel model)
    {
        var settings = await _settingsService.GetFromDatabaseAsync() ?? new SiteSettings();
        model.MoMoQrImageUrl = settings.MoMoQrImageUrl;
        model.ZaloPayQrImageUrl = settings.ZaloPayQrImageUrl;
        PopulateProviderStatuses(model);

        if (model.BankTransferEnabled)
        {
            if (string.IsNullOrWhiteSpace(model.BankName))
                ModelState.AddModelError(nameof(model.BankName), "Nhập tên ngân hàng.");
            if (string.IsNullOrWhiteSpace(model.BankAccountName))
                ModelState.AddModelError(nameof(model.BankAccountName), "Nhập tên chủ tài khoản.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(
                    model.BankCode ?? string.Empty,
                    @"^[A-Za-z0-9]{2,10}$"))
                ModelState.AddModelError(nameof(model.BankCode), "Mã ngân hàng không hợp lệ.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(
                    model.BankBin ?? string.Empty,
                    @"^\d{6}$"))
                ModelState.AddModelError(nameof(model.BankBin), "Mã BIN phải gồm 6 chữ số.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(
                    model.BankAccountNumber ?? string.Empty,
                    @"^[A-Za-z0-9-]{5,30}$"))
                ModelState.AddModelError(nameof(model.BankAccountNumber), "Số tài khoản không hợp lệ.");
        }

        if (model.MoMoEnabled &&
            (string.IsNullOrWhiteSpace(model.MoMoRecipientName) ||
             !HasQrImage(model.MoMoQrImage, model.MoMoQrImageUrl)))
        {
            ModelState.AddModelError(
                nameof(model.MoMoQrImage),
                "Để bật MoMo, cần nhập tên người nhận và tải lên ảnh QR MoMo hợp lệ.");
        }

        if (model.ZaloPayEnabled &&
            (string.IsNullOrWhiteSpace(model.ZaloPayRecipientName) ||
             !HasQrImage(model.ZaloPayQrImage, model.ZaloPayQrImageUrl)))
        {
            ModelState.AddModelError(
                nameof(model.ZaloPayQrImage),
                "Để bật ZaloPay, cần nhập tên người nhận và tải lên ảnh QR ZaloPay hợp lệ.");
        }

        if (model.MoMoQrImage is { Length: > 0 } &&
            !await IsValidQrImageAsync(model.MoMoQrImage))
        {
            ModelState.AddModelError(
                nameof(model.MoMoQrImage),
                "Ảnh MoMo phải là PNG, JPG hoặc WEBP hợp lệ, tối đa 2 MB.");
        }

        if (model.ZaloPayQrImage is { Length: > 0 } &&
            !await IsValidQrImageAsync(model.ZaloPayQrImage))
        {
            ModelState.AddModelError(
                nameof(model.ZaloPayQrImage),
                "Ảnh ZaloPay phải là PNG, JPG hoặc WEBP hợp lệ, tối đa 2 MB.");
        }

        if (!ModelState.IsValid)
            return View(model);

        string? newMoMoImage = null;
        string? newZaloPayImage = null;
        var oldMoMoImage = settings.MoMoQrImageUrl;
        var oldZaloPayImage = settings.ZaloPayQrImageUrl;

        try
        {
            if (model.MoMoQrImage is { Length: > 0 })
                newMoMoImage = await SaveQrImageAsync(model.MoMoQrImage);
            if (model.ZaloPayQrImage is { Length: > 0 })
                newZaloPayImage = await SaveQrImageAsync(model.ZaloPayQrImage);

            settings.CashOnDeliveryEnabled = model.CashOnDeliveryEnabled;
            settings.BankTransferEnabled = model.BankTransferEnabled;
            settings.BankName = model.BankName?.Trim() ?? string.Empty;
            settings.BankCode = model.BankCode?.Trim().ToUpperInvariant() ?? string.Empty;
            settings.BankBin = model.BankBin?.Trim() ?? string.Empty;
            settings.BankAccountNumber = model.BankAccountNumber?.Trim() ?? string.Empty;
            settings.BankAccountName = model.BankAccountName?.Trim().ToUpperInvariant() ?? string.Empty;
            settings.VietQrUseOfficialApi = model.VietQrUseOfficialApi;
            settings.MoMoEnabled = model.MoMoEnabled;
            settings.MoMoRecipientName = model.MoMoRecipientName?.Trim() ?? string.Empty;
            settings.MoMoQrImageUrl =
                newMoMoImage ?? oldMoMoImage;
            settings.ZaloPayEnabled = model.ZaloPayEnabled;
            settings.ZaloPayRecipientName = model.ZaloPayRecipientName?.Trim() ?? string.Empty;
            settings.ZaloPayQrImageUrl =
                newZaloPayImage ?? oldZaloPayImage;

            await _settingsService.SaveAsync(settings);
        }
        catch (Exception ex)
        {
            DeleteQrImage(newMoMoImage);
            DeleteQrImage(newZaloPayImage);
            _logger.LogError(ex, "Could not save payment method configuration.");
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu cấu hình thanh toán. Vui lòng thử lại.");
            model.MoMoQrImageUrl = oldMoMoImage;
            model.ZaloPayQrImageUrl = oldZaloPayImage;
            return View(model);
        }

        if (newMoMoImage != null)
            DeleteQrImage(oldMoMoImage);
        if (newZaloPayImage != null)
            DeleteQrImage(oldZaloPayImage);

        TempData["Success"] = "Đã lưu cấu hình phương thức thanh toán.";
        return RedirectToAction(nameof(Configuration));
    }

    private PaymentMethodsEditViewModel ToPaymentMethodsViewModel(
        SiteSettings? settings)
    {
        var model = new PaymentMethodsEditViewModel
        {
            CashOnDeliveryEnabled = settings?.CashOnDeliveryEnabled ?? true,
            BankTransferEnabled = settings?.BankTransferEnabled ?? false,
            MoMoEnabled = settings?.MoMoEnabled ?? false,
            ZaloPayEnabled = settings?.ZaloPayEnabled ?? false,
            VietQrUseOfficialApi = settings?.VietQrUseOfficialApi ?? true,
            BankName = string.IsNullOrWhiteSpace(settings?.BankName)
                ? "MB Bank"
                : settings.BankName,
            BankCode = string.IsNullOrWhiteSpace(settings?.BankCode)
                ? "MB"
                : settings.BankCode,
            BankBin = string.IsNullOrWhiteSpace(settings?.BankBin)
                ? "970422"
                : settings.BankBin,
            BankAccountNumber = string.IsNullOrWhiteSpace(settings?.BankAccountNumber)
                ? "9128052006"
                : settings.BankAccountNumber,
            BankAccountName = string.IsNullOrWhiteSpace(settings?.BankAccountName)
                ? "TRAN VAN THIEN"
                : settings.BankAccountName,
            MoMoRecipientName = string.IsNullOrWhiteSpace(settings?.MoMoRecipientName)
                ? "TRAN VAN THIEN"
                : settings.MoMoRecipientName,
            ZaloPayRecipientName = string.IsNullOrWhiteSpace(settings?.ZaloPayRecipientName)
                ? "TRAN VAN THIEN"
                : settings.ZaloPayRecipientName,
            MoMoQrImageUrl = settings?.MoMoQrImageUrl ?? string.Empty,
            ZaloPayQrImageUrl = settings?.ZaloPayQrImageUrl ?? string.Empty
        };
        PopulateProviderStatuses(model);
        return model;
    }

    private void PopulateProviderStatuses(PaymentMethodsEditViewModel model)
    {
        model.VietQrApiConfigured = _vietQrPaymentService.IsApiConfigured;
        model.MoMoMerchantConfigured = _moMoPaymentService.HasMerchantCredentials;
        model.ZaloPayMerchantConfigured = _zaloPayPaymentService.HasMerchantCredentials;
    }

    private bool HasQrImage(IFormFile? newImage, string? currentImageUrl) =>
        newImage is { Length: > 0 } ||
        IsManagedPaymentQrImage(currentImageUrl) &&
        System.IO.File.Exists(GetQrImagePath(currentImageUrl!));

    private static async Task<bool> IsValidQrImageAsync(IFormFile image)
    {
        if (image.Length <= 0 || image.Length > MaximumQrUploadBytes)
            return false;

        var extension = Path.GetExtension(image.FileName).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg" or ".webp"))
            return false;

        var header = new byte[12];
        await using var stream = image.OpenReadStream();
        var read = await stream.ReadAsync(header);
        var isPng = read >= 8 &&
                    header.AsSpan(0, 8).SequenceEqual(
                        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var isJpeg = read >= 3 &&
                     header[0] == 0xFF &&
                     header[1] == 0xD8 &&
                     header[2] == 0xFF;
        var isWebp = read >= 12 &&
                     header.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                     header.AsSpan(8, 4).SequenceEqual("WEBP"u8);

        return extension switch
        {
            ".png" => isPng,
            ".jpg" or ".jpeg" => isJpeg,
            ".webp" => isWebp,
            _ => false
        };
    }

    private async Task<string> SaveQrImageAsync(IFormFile image)
    {
        if (string.IsNullOrWhiteSpace(_environment.WebRootPath))
            throw new InvalidOperationException("WebRootPath is not configured.");

        var folder = Path.Combine(
            _environment.WebRootPath,
            "uploads",
            "payment-methods");
        Directory.CreateDirectory(folder);

        var extension = Path.GetExtension(image.FileName).ToLowerInvariant();
        var fileName =
            $"{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}{extension}";
        var path = Path.Combine(folder, fileName);
        try
        {
            await using var output = new FileStream(
                path,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None);
            await image.CopyToAsync(output);
        }
        catch
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
            throw;
        }

        return $"/{PaymentUploadFolder}/{fileName}";
    }

    private static bool IsManagedPaymentQrImage(string? imageUrl)
    {
        const string prefix = "/uploads/payment-methods/";
        if (string.IsNullOrWhiteSpace(imageUrl) ||
            !imageUrl.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var fileName = imageUrl[prefix.Length..];
        return Path.GetFileName(fileName) == fileName &&
               Regex.IsMatch(
                   fileName,
                   @"^[A-F0-9]{32}\.(png|jpe?g|webp)$",
                   RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private string GetQrImagePath(string imageUrl)
    {
        if (!IsManagedPaymentQrImage(imageUrl) ||
            string.IsNullOrWhiteSpace(_environment.WebRootPath))
        {
            throw new InvalidOperationException("Stored payment QR path is invalid.");
        }

        var path = Path.GetFullPath(Path.Combine(
            _environment.WebRootPath,
            "uploads",
            "payment-methods",
            Path.GetFileName(imageUrl)));
        var folder = Path.GetFullPath(Path.Combine(
            _environment.WebRootPath,
            "uploads",
            "payment-methods")) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Stored payment QR path is outside its upload folder.");
        return path;
    }

    private void DeleteQrImage(string? imageUrl)
    {
        if (!IsManagedPaymentQrImage(imageUrl) ||
            string.IsNullOrWhiteSpace(_environment.WebRootPath))
        {
            return;
        }

        try
        {
            var path = GetQrImagePath(imageUrl!);
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not delete old payment QR image {ImageUrl}.", imageUrl);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? keyword,
        string? paymentMethod,
        string? paymentStatus)
    {
        var supportedMethods = new[]
        {
            PaymentMethods.BankTransfer,
            PaymentMethods.ZaloPay,
            PaymentMethods.MoMo,
            PaymentMethods.CashOnDelivery
        };
        var filter = Builders<Order>.Filter.Or(
            Builders<Order>.Filter.Exists("paymentDetails.provider", true),
            Builders<Order>.Filter.In(order => order.PaymentMethod, supportedMethods),
            Builders<Order>.Filter.Exists("paymentMethod", false));

        if (paymentMethod is PaymentMethods.BankTransfer or
            PaymentMethods.ZaloPay or PaymentMethods.MoMo or
            PaymentMethods.CashOnDelivery)
        {
            filter &= Builders<Order>.Filter.Eq(x => x.PaymentMethod, paymentMethod);
        }
        else
        {
            paymentMethod = null;
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var regex = new BsonRegularExpression(
                Regex.Escape(keyword.Trim()),
                "i");
            filter &= Builders<Order>.Filter.Or(
                Builders<Order>.Filter.Regex(x => x.OrderCode, regex),
                Builders<Order>.Filter.Regex(x => x.CustomerName, regex),
                Builders<Order>.Filter.Regex(x => x.Phone, regex),
                Builders<Order>.Filter.Regex(x => x.Email, regex),
                Builders<Order>.Filter.Regex(
                    "paymentDetails.gatewayTransactionId",
                    regex),
                Builders<Order>.Filter.Regex(
                    "paymentDetails.transactionRefId",
                    regex),
                Builders<Order>.Filter.Regex(
                    "paymentDetails.bankTransactionReference",
                    regex));
        }

        var orders = await _orders.Find(filter)
            .SortByDescending(order => order.CreatedAt)
            .ToListAsync();
        var rows = orders
            .Select(order => new AdminPaymentRowViewModel
            {
                Order = order,
                Status = OrderPaymentService.GetEffectiveStatus(order)
            })
            .ToList();

        if (paymentStatus is PaymentStatuses.Unpaid or
            PaymentStatuses.Pending or PaymentStatuses.Paid or
            PaymentStatuses.Failed or PaymentStatuses.Expired or
            PaymentStatuses.Refunded)
        {
            rows = rows
                .Where(row => row.Status == paymentStatus)
                .ToList();
        }
        else
        {
            paymentStatus = null;
        }

        return View(new AdminPaymentsViewModel
        {
            Payments = rows,
            Keyword = keyword,
            PaymentMethod = paymentMethod,
            PaymentStatus = paymentStatus,
            TotalCount = rows.Count,
            PendingCount = rows.Count(row =>
                row.Status == PaymentStatuses.Pending),
            PaidCount = rows.Count(row =>
                row.Status == PaymentStatuses.Paid),
            PaidAmount = rows
                .Where(row => row.Status == PaymentStatuses.Paid)
                .Sum(row => row.Order.TotalAmount)
        });
    }

    [HttpGet]
    public async Task<IActionResult> Details(string id)
    {
        if (!ObjectId.TryParse(id, out _))
            return NotFound();

        await _paymentService.MarkExpiredIfDueAsync(id);
        var order = await _orders
            .Find(existing => existing.Id == id)
            .FirstOrDefaultAsync();
        if (order == null ||
            (order.PaymentMethod != PaymentMethods.BankTransfer &&
             order.PaymentMethod != PaymentMethods.MoMo &&
             order.PaymentMethod != PaymentMethods.ZaloPay &&
             order.PaymentMethod != PaymentMethods.CashOnDelivery))
            return NotFound();

        ViewBag.EffectivePaymentStatus =
            OrderPaymentService.GetEffectiveStatus(order);
        return View(order);
    }

    [HttpGet]
    public async Task<IActionResult> QrImage(string id)
    {
        if (!ObjectId.TryParse(id, out _))
            return NotFound();

        var order = await _orders
            .Find(existing => existing.Id == id)
            .FirstOrDefaultAsync();
        if (order?.PaymentDetails?.Provider != "VietQR" ||
            OrderPaymentService.GetEffectiveStatus(order) != PaymentStatuses.Pending)
        {
            return NotFound();
        }

        try
        {
            var image = await _vietQrPaymentService.DownloadQrImageAsync(
                order.PaymentDetails);
            return File(image, "image/png");
        }
        catch (Exception ex) when (
            ex is HttpRequestException ||
            ex is InvalidDataException ||
            ex is InvalidOperationException)
        {
            _logger.LogError(
                ex,
                "Could not render VietQR for order {OrderCode}.",
                order.OrderCode);
            return Problem(
                title: "Không thể hiển thị mã QR",
                detail: "Vui lòng thử lại sau.");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmManualPayment(
        string id,
        string? transactionReference,
        string? note)
    {
        if (!ObjectId.TryParse(id, out _))
            return NotFound();

        if (transactionReference?.Length > 100 || note?.Length > 500)
        {
            TempData["Error"] = "Thông tin xác nhận vượt quá độ dài cho phép.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var adminName = User.Identity?.Name;
        if (string.IsNullOrWhiteSpace(adminId) ||
            string.IsNullOrWhiteSpace(adminName))
        {
            return Forbid();
        }

        var result = await _paymentService.ConfirmManualPaymentAsync(
            id,
            adminId,
            adminName,
            transactionReference?.Trim(),
            note?.Trim());

        if (result.Success &&
            result.Order?.Status == "Đã giao hàng" &&
            MongoDB.Bson.ObjectId.TryParse(result.Order.OwnerId, out _))
        {
            try
            {
                await _membershipService.RecalculateUserAsync(
                    result.Order.OwnerId,
                    "Thanh toán đơn hàng giao thành công",
                    result.Order.Id,
                    invalidatedOrder: false);
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Thanh toán đơn {OrderCode} đã xác nhận nhưng chưa đồng bộ hạng thành viên.",
                    result.Order.OrderCode);
                TempData["Warning"] =
                    "Đã xác nhận thanh toán nhưng chưa đồng bộ hạng thành viên. Hãy chạy Đồng bộ hạng trong Admin Membership.";
            }
        }

        TempData[result.Success ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Details), new { id });
    }
}
