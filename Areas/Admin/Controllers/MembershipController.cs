using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public sealed class MembershipController : Controller
{
    private readonly MembershipService _membershipService;
    private readonly VoucherService _voucherService;
    private readonly ILogger<MembershipController> _logger;

    public MembershipController(
        MembershipService membershipService,
        VoucherService voucherService,
        ILogger<MembershipController> logger)
    {
        _membershipService = membershipService;
        _voucherService = voucherService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var configuration = await _membershipService
            .GetConfigurationAsync(cancellationToken);
        var model = ToViewModel(configuration);
        await PopulateOptionsAsync(model, cancellationToken);
        model.CustomerCounts = await _membershipService
            .GetTierCustomerCountsAsync(cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(
        MembershipAdminConfigurationViewModel model,
        CancellationToken cancellationToken)
    {
        await PopulateOptionsAsync(model, cancellationToken);
        ValidateModel(model);
        if (!ModelState.IsValid)
        {
            model.CustomerCounts = await _membershipService
                .GetTierCustomerCountsAsync(cancellationToken);
            return View("Index", model);
        }

        var configuration = new MembershipConfiguration
        {
            AllowDowngradeOnInvalidatedOrders =
                model.AllowDowngradeOnInvalidatedOrders,
            BirthdayVoucherTemplateId =
                string.IsNullOrWhiteSpace(model.BirthdayVoucherTemplateId)
                    ? null
                    : model.BirthdayVoucherTemplateId,
            Tiers = model.Tiers.Select(tier => new MembershipTier
            {
                Key = tier.Key,
                Name = tier.Name.Trim(),
                MinimumOrders = tier.MinimumOrders,
                MaximumOrders = tier.MaximumOrders,
                BadgeImage = tier.BadgeImage.Trim(),
                VoucherTemplateId = string.IsNullOrWhiteSpace(tier.VoucherTemplateId)
                    ? null
                    : tier.VoucherTemplateId,
                Benefits = (tier.Benefits ?? new List<MembershipBenefitEditViewModel>())
                    .Where(benefit => !string.IsNullOrWhiteSpace(benefit.Name))
                    .Select(benefit => new MembershipBenefit
                    {
                        Name = benefit.Name.Trim(),
                        Description = (benefit.Description ?? string.Empty).Trim(),
                        Enabled = benefit.Enabled
                    })
                    .ToList()
            }).ToList()
        };

        try
        {
            await _membershipService.SaveConfigurationAsync(
                configuration,
                cancellationToken);
        }
        catch (Exception exception) when (
            exception is ArgumentException ||
            exception is MongoDB.Driver.MongoException)
        {
            _logger.LogError(exception, "Không thể lưu cấu hình hạng thành viên.");
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu cấu hình hạng thành viên. Vui lòng kiểm tra dữ liệu và thử lại.");
            model.CustomerCounts = new Dictionary<string, long>();
            return View("Index", model);
        }

        try
        {
            var updatedCustomers = await _membershipService
                .RecalculateAllCustomersAsync(
                    invalidatedOrder: false,
                    cancellationToken);
            TempData["Success"] =
                $"Đã lưu cấu hình và đồng bộ hạng cho {updatedCustomers} khách hàng.";
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Đã lưu cấu hình hạng nhưng không thể đồng bộ toàn bộ khách hàng.");
            TempData["Warning"] =
                "Đã lưu cấu hình nhưng chưa đồng bộ hết hạng thành viên. Hãy chạy Đồng bộ lại.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Synchronize(
        CancellationToken cancellationToken)
    {
        try
        {
            var count = await _membershipService
                .RecalculateAllCustomersAsync(
                    invalidatedOrder: true,
                    cancellationToken);
            TempData["Success"] =
                $"Đã đồng bộ dữ liệu hạng cho {count} tài khoản khách hàng.";
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Không thể đồng bộ hạng thành viên.");
            TempData["Error"] =
                "Không thể đồng bộ hạng thành viên. Vui lòng thử lại hoặc kiểm tra kết nối dữ liệu.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Customers(
        string tierKey,
        CancellationToken cancellationToken)
    {
        var model = await _membershipService
            .GetCustomersByTierAsync(tierKey, cancellationToken);
        return model == null ? NotFound() : View(model);
    }

    [HttpGet]
    public async Task<IActionResult> History(
        CancellationToken cancellationToken)
    {
        var history = await _membershipService
            .GetRecentHistoryAsync(limit: 300, cancellationToken: cancellationToken);
        return View(history);
    }

    private async Task PopulateOptionsAsync(
        MembershipAdminConfigurationViewModel model,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var vouchers = await _voucherService.GetAllAsync();
        model.AvailableVouchers = vouchers
            .Where(voucher => voucher.IsActive &&
                              voucher.EndsAtUtc > now &&
                              voucher.EndsAtUtc > voucher.StartsAtUtc &&
                              (voucher.UsageLimit == null ||
                               voucher.UsedCount < voucher.UsageLimit))
            .Select(voucher => new MembershipVoucherOptionViewModel
            {
                Id = voucher.Id ?? string.Empty,
                Label = $"{voucher.Name} ({voucher.Code}) — hết hạn {voucher.EndsAtUtc.ToLocalTime():dd/MM/yyyy}"
            })
            .Where(option => !string.IsNullOrWhiteSpace(option.Id))
            .ToList();
        cancellationToken.ThrowIfCancellationRequested();
    }

    private void ValidateModel(MembershipAdminConfigurationViewModel model)
    {
        if (model.Tiers == null || model.Tiers.Count != 4)
        {
            ModelState.AddModelError(
                nameof(model.Tiers),
                "Cần cấu hình đủ bốn hạng Đồng, Bạc, Vàng và Kim Cương.");
            return;
        }

        var expectedKeys = new[] { "bronze", "silver", "gold", "diamond" };
        for (var index = 0; index < expectedKeys.Length; index++)
        {
            var tier = model.Tiers[index];
            tier.Benefits ??= new List<MembershipBenefitEditViewModel>();
            if (tier.Key != expectedKeys[index])
                ModelState.AddModelError(nameof(model.Tiers), "Thứ tự hạng không hợp lệ.");

            if (!IsManagedBadgePath(tier.BadgeImage))
            {
                ModelState.AddModelError(
                    $"Tiers[{index}].BadgeImage",
                    "Ảnh huy hiệu phải nằm trong /images/membership/ hoặc /uploads/.");
            }

            if (index == 0 && tier.MinimumOrders != 0)
                ModelState.AddModelError(
                    $"Tiers[{index}].MinimumOrders",
                    "Hạng Đồng phải bắt đầu từ 0 đơn.");

            if (tier.MaximumOrders.HasValue &&
                tier.MaximumOrders.Value < tier.MinimumOrders)
            {
                ModelState.AddModelError(
                    $"Tiers[{index}].MaximumOrders",
                    "Số đơn tối đa không được nhỏ hơn số đơn tối thiểu.");
            }

            for (var benefitIndex = 0;
                 benefitIndex < tier.Benefits.Count;
                 benefitIndex++)
            {
                var benefit = tier.Benefits[benefitIndex];
                if ((benefit.Name?.Length ?? 0) > 80 ||
                    (benefit.Description?.Length ?? 0) > 300)
                {
                    ModelState.AddModelError(
                        $"Tiers[{index}].Benefits[{benefitIndex}]",
                        "Tên quyền lợi tối đa 80 ký tự và mô tả tối đa 300 ký tự.");
                }
            }

            if (index < expectedKeys.Length - 1 &&
                (!tier.MaximumOrders.HasValue ||
                 model.Tiers[index + 1].MinimumOrders != tier.MaximumOrders.Value + 1))
            {
                ModelState.AddModelError(
                    $"Tiers[{index}].MaximumOrders",
                    "Khoảng đơn hàng phải liên tục, không chồng lấn và không có khoảng trống.");
            }
        }

        if (model.Tiers.Count == 4 && model.Tiers[3].MaximumOrders.HasValue)
        {
            ModelState.AddModelError(
                "Tiers[3].MaximumOrders",
                "Hạng Kim Cương không có số đơn tối đa.");
        }

        var availableIds = model.AvailableVouchers
            .Select(voucher => voucher.Id)
            .ToHashSet(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(model.BirthdayVoucherTemplateId) &&
            (!ObjectId.TryParse(model.BirthdayVoucherTemplateId, out _) ||
             !availableIds.Contains(model.BirthdayVoucherTemplateId)))
        {
            ModelState.AddModelError(
                nameof(model.BirthdayVoucherTemplateId),
                "Voucher sinh nhật đã chọn không còn hoạt động, hết hạn hoặc hết lượt.");
        }

        for (var index = 0; index < model.Tiers.Count; index++)
        {
            var tier = model.Tiers[index];
            if (!string.IsNullOrWhiteSpace(tier.VoucherTemplateId) &&
                (!ObjectId.TryParse(tier.VoucherTemplateId, out _) ||
                 !availableIds.Contains(tier.VoucherTemplateId)))
            {
                ModelState.AddModelError(
                    $"Tiers[{index}].VoucherTemplateId",
                    "Voucher đã chọn không còn hoạt động, hết hạn hoặc hết lượt.");
            }
        }
    }

    private static bool IsManagedBadgePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) &&
        (path.StartsWith("/images/membership/", StringComparison.OrdinalIgnoreCase) ||
         path.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase)) &&
        !path.Contains("..", StringComparison.Ordinal);

    private static MembershipAdminConfigurationViewModel ToViewModel(
        MembershipConfiguration configuration) =>
        new()
        {
            AllowDowngradeOnInvalidatedOrders =
                configuration.AllowDowngradeOnInvalidatedOrders,
            BirthdayVoucherTemplateId = configuration.BirthdayVoucherTemplateId,
            Tiers = configuration.Tiers.Select(tier => new MembershipTierEditViewModel
            {
                Key = tier.Key,
                Name = tier.Name,
                MinimumOrders = tier.MinimumOrders,
                MaximumOrders = tier.MaximumOrders,
                BadgeImage = tier.BadgeImage,
                VoucherTemplateId = tier.VoucherTemplateId,
                Benefits = (tier.Benefits ?? new List<MembershipBenefit>())
                    .Select(benefit => new MembershipBenefitEditViewModel
                    {
                        Name = benefit.Name,
                        Description = benefit.Description,
                        Enabled = benefit.Enabled
                    })
                    .ToList()
            }).ToList()
        };
}
