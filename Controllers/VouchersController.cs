using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers;

public sealed class VouchersController : Controller
{
    private readonly VoucherService _voucherService;
    private readonly CustomerVoucherService _customerVoucherService;

    public VouchersController(
        VoucherService voucherService,
        CustomerVoucherService customerVoucherService)
    {
        _voucherService = voucherService;
        _customerVoucherService = customerVoucherService;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var now = DateTime.UtcNow;
        var vouchers = await _voucherService.GetCatalogAsync(userId);
        var sections = new List<VoucherCatalogSectionViewModel>
        {
            CreateSection(vouchers, "Hot", "Mã giảm giá HOT theo khung giờ", "Ưu đãi đang diễn ra, có thời hạn sử dụng cụ thể.", "bi-lightning-charge-fill", now),
            CreateSection(vouchers, "Partner", "Ưu đãi đối tác", "Các chương trình áp dụng theo điều kiện của từng voucher.", "bi-people-fill", now),
            CreateSection(vouchers, "Storewide", "Mã giảm giá áp dụng toàn sàn", "Mã có thể dùng cho toàn bộ hoặc nhóm sản phẩm được chỉ định.", "bi-shop", now),
            CreateSection(vouchers, "CustomerExclusive", "Mã giảm giá dành riêng cho khách hàng", "Ưu đãi được Admin gán riêng cho tài khoản của bạn.", "bi-person-heart", now),
            new()
            {
                Key = "upcoming",
                Title = "Mã giảm giá sắp diễn ra",
                Description = "Lưu mã trước và quay lại sử dụng khi chương trình bắt đầu.",
                Icon = "bi-calendar-event",
                Vouchers = vouchers
                    .Where(voucher => voucher.StartsAtUtc > now &&
                                      voucher.EndsAtUtc > now)
                    .OrderBy(voucher => voucher.StartsAtUtc)
                    .ThenBy(voucher => voucher.DisplayOrder)
                    .ToList()
            },
            new()
            {
                Key = "expired",
                Title = "Mã giảm giá đã hết hạn",
                Description = "Các chương trình đã kết thúc được lưu để khách tiện tra cứu.",
                Icon = "bi-clock-history",
                IsExpired = true,
                Vouchers = vouchers
                    .Where(voucher => voucher.EndsAtUtc <= now)
                    .OrderByDescending(voucher => voucher.EndsAtUtc)
                    .ThenBy(voucher => voucher.DisplayOrder)
                    .ToList()
            }
        };

        return View(new VoucherCatalogViewModel
        {
            CurrentUserId = userId,
            IsAuthenticated = User.Identity?.IsAuthenticated == true,
            ServerNowUtc = now,
            Sections = sections
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (User.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(userId))
        {
            return RedirectToAction(
                "Login",
                "Account",
                new { returnUrl = Url.Action(nameof(Index), "Vouchers") });
        }

        var voucher = await _voucherService.GetByIdAsync(id);
        if (voucher == null ||
            !voucher.IsActive ||
            voucher.EndsAtUtc <= DateTime.UtcNow ||
            !VoucherService.CanAccess(voucher, userId))
        {
            TempData["VoucherError"] = "Mã này không còn khả dụng cho tài khoản của bạn.";
            return RedirectToAction(nameof(Index));
        }

        var saved = await _customerVoucherService.SaveAsync(userId, voucher);
        TempData[saved ? "VoucherSuccess" : "VoucherInfo"] = saved
            ? "Đã lưu mã vào ví voucher của bạn."
            : "Mã này đã có trong ví voucher của bạn.";
        return RedirectToAction(nameof(Index));
    }

    private static VoucherCatalogSectionViewModel CreateSection(
        IEnumerable<Voucher> vouchers,
        string group,
        string title,
        string description,
        string icon,
        DateTime now)
    {
        return new VoucherCatalogSectionViewModel
        {
            Key = group.ToLowerInvariant(),
            Title = title,
            Description = description,
            Icon = icon,
            Vouchers = vouchers
                .Where(voucher => voucher.DisplayGroup == group &&
                                  voucher.StartsAtUtc <= now &&
                                  voucher.EndsAtUtc > now)
                .OrderBy(voucher => voucher.DisplayOrder)
                .ThenBy(voucher => voucher.EndsAtUtc)
                .ToList()
        };
    }
}
