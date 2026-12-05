using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Driver;
using NAU_BOOKS.Web.Areas.Admin.Models;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public sealed class VouchersController : Controller
{
    private static readonly TimeSpan VietnamUtcOffset = TimeSpan.FromHours(7);
    private static readonly HashSet<string> DisplayGroups = new(
        new[] { "Hot", "Partner", "Storewide", "CustomerExclusive" },
        StringComparer.Ordinal);

    private readonly VoucherService _voucherService;
    private readonly BookService _bookService;
    private readonly CategoryService _categoryService;
    private readonly AccountService _accountService;
    private readonly ILogger<VouchersController> _logger;

    public VouchersController(
        VoucherService voucherService,
        BookService bookService,
        CategoryService categoryService,
        AccountService accountService,
        ILogger<VouchersController> logger)
    {
        _voucherService = voucherService;
        _bookService = bookService;
        _categoryService = categoryService;
        _accountService = accountService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? keyword, string? status)
    {
        var vouchers = await _voucherService.GetAllAsync();
        var discountTotals = await _voucherService.GetDiscountTotalsAsync();
        var now = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var search = keyword.Trim();
            vouchers = vouchers.Where(voucher =>
                    voucher.Code.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    voucher.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            vouchers = vouchers.Where(voucher =>
                    string.Equals(GetStatus(voucher, now), status, StringComparison.Ordinal))
                .ToList();
        }

        ViewBag.Keyword = keyword;
        ViewBag.SelectedStatus = status;
        return View(vouchers.Select(voucher => new VoucherAdminListEntry
        {
            Voucher = voucher,
            TotalDiscountAmount = voucher.Id != null &&
                                  discountTotals.TryGetValue(voucher.Id, out var total)
                ? total
                : 0
        }).ToList());
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var localNow = DateTime.SpecifyKind(
            DateTime.UtcNow.Add(VietnamUtcOffset),
            DateTimeKind.Unspecified);
        var model = new VoucherEditViewModel
        {
            StartsAtLocal = localNow,
            EndsAtLocal = localNow.AddDays(7)
        };
        await PopulateOptionsAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(VoucherEditViewModel model)
    {
        await ValidateFormAsync(model);
        if (!ModelState.IsValid)
        {
            await PopulateOptionsAsync(model);
            return View(model);
        }

        try
        {
            await _voucherService.CreateAsync(ToVoucher(model));
            TempData["Success"] = "Đã tạo mã giảm giá.";
            return RedirectToAction(nameof(Index));
        }
        catch (MongoWriteException ex)
            when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            ModelState.AddModelError(nameof(model.Code), "Mã giảm giá đã tồn tại.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tạo voucher {VoucherCode}.", model.Code);
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu mã giảm giá. Vui lòng kiểm tra kết nối dữ liệu và thử lại.");
        }

        await PopulateOptionsAsync(model);
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var voucher = await _voucherService.GetByIdAsync(id);
        if (voucher == null)
            return NotFound();

        var model = ToEditViewModel(voucher);
        await PopulateOptionsAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, VoucherEditViewModel model)
    {
        var existing = await _voucherService.GetByIdAsync(id);
        if (existing == null)
            return NotFound();

        model.Id = id;
        await ValidateFormAsync(model);
        if (!ModelState.IsValid)
        {
            await PopulateOptionsAsync(model);
            return View(model);
        }

        try
        {
            var updated = await _voucherService.UpdateAsync(
                id,
                ToVoucher(model),
                model.ExpectedUpdatedAtTicks);
            if (!updated)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Mã vừa được thay đổi bởi yêu cầu khác. Hãy tải lại trang và thử lại.");
                await PopulateOptionsAsync(model);
                return View(model);
            }

            TempData["Success"] = "Đã cập nhật mã giảm giá.";
            return RedirectToAction(nameof(Index));
        }
        catch (MongoWriteException ex)
            when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            ModelState.AddModelError(nameof(model.Code), "Mã giảm giá đã tồn tại.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể cập nhật voucher {VoucherId}.", id);
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu thay đổi. Vui lòng thử lại.");
        }

        await PopulateOptionsAsync(model);
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(string id)
    {
        var voucher = await _voucherService.GetByIdAsync(id);
        if (voucher == null)
            return NotFound();

        var orders = await _voucherService.GetOrdersUsingVoucherAsync(id);
        return View(new VoucherAdminDetailsViewModel
        {
            Voucher = voucher,
            Orders = orders
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(string id)
    {
        if (!await _voucherService.ToggleActiveAsync(id))
            TempData["Error"] = "Không tìm thấy mã hoặc trạng thái vừa thay đổi.";
        else
            TempData["Success"] = "Đã cập nhật trạng thái mã giảm giá.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var result = await _voucherService.DeleteAsync(id);
        if (!result.Success)
        {
            TempData["Error"] = "Không tìm thấy mã hoặc mã vừa được thay đổi.";
        }
        else if (result.Disabled)
        {
            TempData["Success"] =
                "Mã đã phát sinh lượt sử dụng nên được vô hiệu hóa để giữ lịch sử đơn hàng.";
        }
        else
        {
            TempData["Success"] = "Đã xóa mã giảm giá chưa được sử dụng.";
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task ValidateFormAsync(VoucherEditViewModel model)
    {
        model.ApplicableCategories ??= new List<string>();
        model.ApplicableBookIds ??= new List<string>();
        model.ExcludedBookIds ??= new List<string>();
        model.ApplicableUserIds ??= new List<string>();
        model.Code = VoucherService.NormalizeCode(model.Code);

        if (!VoucherService.IsValidCode(model.Code))
            ModelState.AddModelError(nameof(model.Code), "Mã chỉ gồm chữ cái, chữ số, dấu gạch ngang hoặc gạch dưới.");

        if (model.StartsAtLocal == default ||
            model.EndsAtLocal == default)
        {
            ModelState.AddModelError(
                nameof(model.StartsAtLocal),
                "Vui lòng nhập thời gian bắt đầu và kết thúc.");
        }

        if (model.StartsAtLocal >= model.EndsAtLocal)
            ModelState.AddModelError(nameof(model.EndsAtLocal), "Thời gian kết thúc phải sau thời gian bắt đầu.");

        if (!DisplayGroups.Contains(model.DisplayGroup))
            ModelState.AddModelError(nameof(model.DisplayGroup), "Nhóm mã không hợp lệ.");

        if (model.DiscountType == "Percentage" && model.DiscountValue > 100)
            ModelState.AddModelError(nameof(model.DiscountValue), "Mức giảm theo phần trăm không được vượt quá 100%.");
        else if (model.DiscountType != "Percentage" &&
                 model.DiscountType != "FixedAmount")
            ModelState.AddModelError(nameof(model.DiscountType), "Loại giảm giá không hợp lệ.");

        if (model.DiscountType != "Percentage")
            model.MaximumDiscountAmount = null;

        if (model.UsageLimit is < 1)
            ModelState.AddModelError(nameof(model.UsageLimit), "Giới hạn lượt dùng phải lớn hơn 0.");

        if (!model.IsPublic && model.ApplicableUserIds.Count == 0)
        {
            ModelState.AddModelError(
                nameof(model.ApplicableUserIds),
                "Mã riêng tư cần được gán cho ít nhất một khách hàng.");
        }

        if (!string.IsNullOrWhiteSpace(model.BannerImage) &&
            !IsAllowedImageUrl(model.BannerImage))
        {
            ModelState.AddModelError(
                nameof(model.BannerImage),
                "Ảnh chỉ được dùng đường dẫn nội bộ hoặc URL HTTPS.");
        }

        if (!model.IsPublic)
            model.DisplayGroup = "CustomerExclusive";

        var categories = await _categoryService.GetAllAsync();
        var books = await _bookService.GetAllAsync();
        var customers = await _accountService.GetCustomersAsync();

        ValidateSelectedIds(
            model.ApplicableCategories,
            categories.Select(category => category.Id),
            nameof(model.ApplicableCategories),
            "Danh mục");
        ValidateSelectedIds(
            model.ApplicableBookIds,
            books.Select(book => book.Id),
            nameof(model.ApplicableBookIds),
            "Sách áp dụng");
        ValidateSelectedIds(
            model.ExcludedBookIds,
            books.Select(book => book.Id),
            nameof(model.ExcludedBookIds),
            "Sách loại trừ");
        ValidateSelectedIds(
            model.ApplicableUserIds,
            customers.Select(customer => customer.Id),
            nameof(model.ApplicableUserIds),
            "Khách hàng");
    }

    private void ValidateSelectedIds(
        IEnumerable<string> selectedIds,
        IEnumerable<string?> availableIds,
        string field,
        string label)
    {
        var selected = selectedIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var available = availableIds
            .Where(id => id != null)
            .ToHashSet(StringComparer.Ordinal);

        if (selected.Any(id =>
                !MongoDB.Bson.ObjectId.TryParse(id, out _) ||
                !available.Contains(id)))
        {
            ModelState.AddModelError(field, $"Có {label.ToLowerInvariant()} không hợp lệ.");
        }
    }

    private static bool IsAllowedImageUrl(string imageUrl)
    {
        var value = imageUrl.Trim();
        if (value.StartsWith("/", StringComparison.Ordinal) &&
            !value.StartsWith("//", StringComparison.Ordinal) &&
            !value.Contains('\\'))
        {
            return true;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               uri.Scheme == Uri.UriSchemeHttps;
    }

    private async Task PopulateOptionsAsync(VoucherEditViewModel model)
    {
        var categories = await _categoryService.GetAllAsync();
        var books = await _bookService.GetAllAsync();
        var customers = await _accountService.GetCustomersAsync();

        model.CategoryOptions = categories
            .Where(category => category.Id != null)
            .Select(category => new SelectListItem(
                category.Name + (category.IsActive ? string.Empty : " (đã tắt)"),
                category.Id))
            .ToList();
        model.BookOptions = books
            .Where(book => book.Id != null)
            .Select(book => new SelectListItem(
                book.Title + (book.IsActive ? string.Empty : " (đã tắt)"),
                book.Id))
            .ToList();
        model.CustomerOptions = customers
            .Where(customer => customer.Id != null)
            .Select(customer => new SelectListItem(
                $"{customer.FullName} ({customer.Email})",
                customer.Id))
            .ToList();
    }

    private static Voucher ToVoucher(VoucherEditViewModel model)
    {
        var startsAt = DateTime.SpecifyKind(
            model.StartsAtLocal,
            DateTimeKind.Unspecified);
        var endsAt = DateTime.SpecifyKind(
            model.EndsAtLocal,
            DateTimeKind.Unspecified);

        return new Voucher
        {
            Id = model.Id,
            Code = model.Code,
            Name = model.Name.Trim(),
            Description = model.Description?.Trim() ?? string.Empty,
            DiscountType = model.DiscountType,
            DiscountValue = model.DiscountValue,
            MinimumOrderAmount = model.MinimumOrderAmount,
            MaximumDiscountAmount = model.MaximumDiscountAmount,
            StartsAtUtc = startsAt.Subtract(VietnamUtcOffset),
            EndsAtUtc = endsAt.Subtract(VietnamUtcOffset),
            UsageLimit = model.UsageLimit,
            PerUserLimit = model.PerUserLimit,
            IsActive = model.IsActive,
            IsPublic = model.IsPublic,
            DisplayGroup = model.DisplayGroup,
            ApplicableCategories = model.ApplicableCategories
                .Distinct(StringComparer.Ordinal).ToList(),
            ApplicableBookIds = model.ApplicableBookIds
                .Distinct(StringComparer.Ordinal).ToList(),
            ExcludedBookIds = model.ExcludedBookIds
                .Distinct(StringComparer.Ordinal).ToList(),
            ApplicableUserIds = model.ApplicableUserIds
                .Distinct(StringComparer.Ordinal).ToList(),
            BannerImage = string.IsNullOrWhiteSpace(model.BannerImage)
                ? null
                : model.BannerImage.Trim(),
            DisplayOrder = model.DisplayOrder
        };
    }

    private static VoucherEditViewModel ToEditViewModel(Voucher voucher) =>
        new()
        {
            Id = voucher.Id,
            ExpectedUpdatedAtTicks = voucher.UpdatedAt.Ticks,
            Code = voucher.Code,
            Name = voucher.Name,
            Description = voucher.Description,
            DiscountType = voucher.DiscountType,
            DiscountValue = voucher.DiscountValue,
            MinimumOrderAmount = voucher.MinimumOrderAmount,
            MaximumDiscountAmount = voucher.MaximumDiscountAmount,
            StartsAtLocal = DateTime.SpecifyKind(
                voucher.StartsAtUtc.Add(VietnamUtcOffset),
                DateTimeKind.Unspecified),
            EndsAtLocal = DateTime.SpecifyKind(
                voucher.EndsAtUtc.Add(VietnamUtcOffset),
                DateTimeKind.Unspecified),
            UsageLimit = voucher.UsageLimit,
            PerUserLimit = voucher.PerUserLimit,
            IsActive = voucher.IsActive,
            IsPublic = voucher.IsPublic,
            DisplayGroup = voucher.DisplayGroup,
            ApplicableCategories = voucher.ApplicableCategories ?? new(),
            ApplicableBookIds = voucher.ApplicableBookIds ?? new(),
            ExcludedBookIds = voucher.ExcludedBookIds ?? new(),
            ApplicableUserIds = voucher.ApplicableUserIds ?? new(),
            BannerImage = voucher.BannerImage,
            DisplayOrder = voucher.DisplayOrder
        };

    private static string GetStatus(Voucher voucher, DateTime now)
    {
        if (!voucher.IsActive)
            return "Disabled";
        if (voucher.UsageLimit is int limit && voucher.UsedCount >= limit)
            return "Exhausted";
        if (voucher.EndsAtUtc <= now)
            return "Expired";
        if (voucher.StartsAtUtc > now)
            return "Upcoming";
        return "Active";
    }
}
