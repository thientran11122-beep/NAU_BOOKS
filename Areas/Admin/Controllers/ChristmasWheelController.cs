using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Areas.Admin.Models;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public sealed class ChristmasWheelController : Controller
{
    private static readonly TimeSpan VietnamUtcOffset = TimeSpan.FromHours(7);
    private const int WinnersPageSize = 30;
    private readonly ChristmasWheelService _wheelService;
    private readonly AccountService _accountService;
    private readonly VoucherService _voucherService;
    private readonly ILogger<ChristmasWheelController> _logger;

    public ChristmasWheelController(
        ChristmasWheelService wheelService,
        AccountService accountService,
        VoucherService voucherService,
        ILogger<ChristmasWheelController> logger)
    {
        _wheelService = wheelService;
        _accountService = accountService;
        _voucherService = voucherService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        try
        {
            return View(new ChristmasWheelAdminIndexViewModel
            {
                Programs = await _wheelService.GetAllProgramsAsync()
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải các chương trình vòng quay.");
            TempData["Error"] = "Không thể tải chương trình. Vui lòng thử lại.";
            return View(new ChristmasWheelAdminIndexViewModel());
        }
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var localNow = DateTime.UtcNow.Add(VietnamUtcOffset);
        var model = new ChristmasWheelProgramEditViewModel
        {
            StartsAtLocal = localNow.AddMinutes(5),
            EndsAtLocal = localNow.AddDays(30),
            DailySpinsPerUser = 1,
            RequireLogin = true
        };
        await PopulateVoucherOptionsAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ChristmasWheelProgramEditViewModel model)
    {
        await PopulateVoucherOptionsAsync(model);
        ValidateForm(model);
        if (!ModelState.IsValid)
            return View(model);

        try
        {
            var startsAtUtc = ToUtc(model.StartsAtLocal);
            var endsAtUtc = ToUtc(model.EndsAtLocal);
            if (model.IsActive &&
                await _wheelService.HasOverlappingActiveProgramAsync(
                    null,
                    startsAtUtc,
                    endsAtUtc))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Đang có chương trình bật trùng thời gian. Hãy tắt chương trình kia hoặc đổi thời gian.");
                return View(model);
            }

            await _wheelService.CreateProgramAsync(ToProgram(model, null));
            TempData["Success"] = "Đã tạo chương trình vòng quay.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tạo chương trình vòng quay {ProgramName}.", model.Name);
            ModelState.AddModelError(string.Empty, "Không thể lưu chương trình. Vui lòng thử lại.");
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var program = await _wheelService.GetByIdAsync(id);
        if (program == null)
            return NotFound();

        var model = ToEditViewModel(program);
        await PopulateVoucherOptionsAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        string id,
        ChristmasWheelProgramEditViewModel model)
    {
        var existing = await _wheelService.GetByIdAsync(id);
        if (existing == null)
            return NotFound();

        model.Id = id;
        await PopulateVoucherOptionsAsync(model);
        if (model.ExpectedUpdatedAtTicks != existing.UpdatedAtUtc.Ticks)
        {
            ModelState.AddModelError(
                string.Empty,
                "Chương trình vừa được cập nhật ở nơi khác. Hãy tải lại trước khi lưu.");
        }
        ValidateForm(model);
        if (!ModelState.IsValid)
            return View(model);

        try
        {
            var updated = ToProgram(model, existing);
            if (updated.IsActive &&
                await _wheelService.HasOverlappingActiveProgramAsync(
                    id,
                    updated.StartsAtUtc,
                    updated.EndsAtUtc))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Đang có chương trình bật trùng thời gian. Hãy tắt chương trình kia hoặc đổi thời gian.");
                return View(model);
            }

            var saved = await _wheelService.UpdateProgramAsync(
                id,
                updated,
                model.ExpectedUpdatedAtTicks);
            if (!saved)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Chương trình vừa thay đổi. Hãy tải lại trước khi lưu.");
                model.ExpectedUpdatedAtTicks = existing.UpdatedAtUtc.Ticks;
                return View(model);
            }

            TempData["Success"] = "Đã cập nhật chương trình và cấu hình phần thưởng.";
            return RedirectToAction(nameof(Index));
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View(model);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể cập nhật chương trình vòng quay {ProgramId}.", id);
            ModelState.AddModelError(string.Empty, "Không thể lưu chương trình. Vui lòng thử lại.");
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(string id)
    {
        try
        {
            var toggled = await _wheelService.ToggleProgramAsync(id);
            TempData[toggled ? "Success" : "Error"] = toggled
                ? "Đã cập nhật trạng thái chương trình."
                : "Không thể bật chương trình: chương trình không tồn tại hoặc đang trùng lịch.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể đổi trạng thái chương trình {ProgramId}.", id);
            TempData["Error"] = "Không thể cập nhật trạng thái. Vui lòng thử lại.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Winners(
        string? programId,
        string? status,
        int page = 1)
    {
        page = Math.Clamp(page, 1, 100000);
        if (status is not ("PendingDelivery" or "VoucherIssued" or "Fulfilled" or "NoPrize"))
            status = null;

        try
        {
            var (spins, totalCount) = await _wheelService.GetSpinsAsync(
                programId,
                status,
                page);
            var accounts = new Dictionary<string, User>(StringComparer.Ordinal);
            foreach (var userId in spins
                         .Where(spin => !string.IsNullOrWhiteSpace(spin.UserId))
                         .Select(spin => spin.UserId!)
                         .Distinct(StringComparer.Ordinal))
            {
                var user = await _accountService.GetByIdAsync(userId);
                if (user != null)
                    accounts[userId] = user;
            }

            var programs = await _wheelService.GetAllProgramsAsync();
            var model = new ChristmasWheelWinnersViewModel
            {
                Programs = programs,
                ProgramId = programId,
                Page = page,
                TotalPages = (int)Math.Ceiling(totalCount / (double)WinnersPageSize),
                Winners = spins.Select(spin =>
                {
                    var account = spin.UserId != null &&
                                  accounts.TryGetValue(spin.UserId, out var found)
                        ? found
                        : null;
                    return new ChristmasWheelWinnerEntryViewModel
                    {
                        Spin = spin,
                        CustomerName = account?.FullName ?? "Khách ẩn danh",
                        CustomerEmail = account?.Email ?? string.Empty
                    };
                }).ToList()
            };
            ViewBag.SelectedStatus = status ?? string.Empty;
            return View(model);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải lịch sử quay thưởng.");
            TempData["Error"] = "Không thể tải lịch sử quay thưởng. Vui lòng thử lại.";
            return View(new ChristmasWheelWinnersViewModel
            {
                Programs = await _wheelService.GetAllProgramsAsync(),
                ProgramId = programId
            });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Fulfill(
        string spinId,
        string? notes,
        string? programId)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        try
        {
            var fulfilled = await _wheelService.FulfillPrizeAsync(
                spinId,
                adminId ?? string.Empty,
                notes);
            TempData[fulfilled ? "Success" : "Error"] = fulfilled
                ? "Đã xác nhận trao phần thưởng."
                : "Phần thưởng không còn ở trạng thái chờ trao hoặc mã lượt quay không hợp lệ.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể xác nhận trao giải cho lượt quay {SpinId}.", spinId);
            TempData["Error"] = "Không thể xác nhận trao giải. Vui lòng thử lại.";
        }

        return RedirectToAction(nameof(Winners), new { programId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GrantTurns(
        string programId,
        string userId,
        int turns,
        string requestId,
        string? reason)
    {
        try
        {
            var account = await _accountService.GetByIdAsync(userId);
            var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (account == null ||
                !string.Equals(account.Role, "Customer", StringComparison.OrdinalIgnoreCase) ||
                adminId == null)
            {
                TempData["Error"] = "Chỉ có thể tặng lượt cho tài khoản khách hàng hợp lệ.";
            }
            else
            {
                var granted = await _wheelService.GrantTurnsAsync(
                    programId,
                    userId,
                    adminId,
                    turns,
                    requestId,
                    reason);
                TempData[granted ? "Success" : "Error"] = granted
                    ? $"Đã cộng {turns} lượt quay."
                    : "Không thể cấp lượt quay. Hãy kiểm tra số lượt và thử lại.";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tặng lượt quay cho tài khoản {UserId}.", userId);
            TempData["Error"] = "Không thể cấp lượt quay. Vui lòng thử lại.";
        }

        return RedirectToAction(nameof(Winners), new { programId });
    }

    private void ValidateForm(ChristmasWheelProgramEditViewModel model)
    {
        if (model.EndsAtLocal <= model.StartsAtLocal)
            ModelState.AddModelError(nameof(model.EndsAtLocal), "Thời gian kết thúc phải sau thời gian bắt đầu.");

        if (model.Prizes.Count is < 1 or > 24)
            ModelState.AddModelError(nameof(model.Prizes), "Hãy cấu hình từ 1 đến 24 phần thưởng.");

        var activePrizes = model.Prizes.Where(prize => prize.IsActive).ToList();
        if (activePrizes.Count == 0)
            ModelState.AddModelError(nameof(model.Prizes), "Cần có ít nhất một phần thưởng đang bật.");

        var totalProbability = activePrizes.Sum(prize => prize.ProbabilityPercent);
        if (activePrizes.Count > 0 && totalProbability != 100m)
            ModelState.AddModelError(nameof(model.Prizes), "Tổng xác suất của các giải đang bật phải bằng 100%.");

        var normalizedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < model.Prizes.Count; index++)
        {
            var prize = model.Prizes[index];
            var prefix = $"{nameof(model.Prizes)}[{index}]";
            if (!normalizedNames.Add(prize.Name.Trim()))
                ModelState.AddModelError($"{prefix}.{nameof(prize.Name)}", "Tên phần thưởng bị trùng.");

            if (prize.ProbabilityPercent * 100m !=
                decimal.Truncate(prize.ProbabilityPercent * 100m))
            {
                ModelState.AddModelError(
                    $"{prefix}.{nameof(prize.ProbabilityPercent)}",
                    "Xác suất chỉ hỗ trợ tối đa hai chữ số thập phân.");
            }

            if (prize.RewardType is not (
                    ChristmasWheelRewardTypes.Physical or
                    ChristmasWheelRewardTypes.VoucherPercentage or
                    ChristmasWheelRewardTypes.VoucherAmount or
                    ChristmasWheelRewardTypes.NoPrize))
            {
                ModelState.AddModelError($"{prefix}.{nameof(prize.RewardType)}", "Loại phần thưởng không hợp lệ.");
            }

            if (prize.RewardType == ChristmasWheelRewardTypes.NoPrize)
            {
                if (prize.InitialQuantity.HasValue)
                    ModelState.AddModelError($"{prefix}.{nameof(prize.InitialQuantity)}", "Giải không trúng thưởng không có tồn kho.");
                continue;
            }

            if (prize.InitialQuantity is null)
                ModelState.AddModelError($"{prefix}.{nameof(prize.InitialQuantity)}", "Hãy nhập số lượng giải ban đầu.");

            if (prize.RewardType is
                    ChristmasWheelRewardTypes.VoucherPercentage or
                    ChristmasWheelRewardTypes.VoucherAmount)
            {
                if (prize.InitialQuantity is not > 0)
                    ModelState.AddModelError($"{prefix}.{nameof(prize.InitialQuantity)}", "Voucher phải có số lượng lớn hơn 0.");
                var voucherTemplate = model.AvailableVouchers.FirstOrDefault(
                    voucher => voucher.Id == prize.VoucherTemplateId);
                if (voucherTemplate == null)
                    ModelState.AddModelError($"{prefix}.{nameof(prize.VoucherTemplateId)}", "Hãy chọn một voucher hiện có và còn hiệu lực.");
                else if (!IsVoucherCompatible(prize.RewardType, voucherTemplate.DiscountType))
                    ModelState.AddModelError($"{prefix}.{nameof(prize.VoucherTemplateId)}", "Loại voucher không khớp với loại phần thưởng.");
            }

            if (!string.IsNullOrWhiteSpace(prize.ImageUrl) &&
                !IsSafeImageUrl(prize.ImageUrl))
            {
                ModelState.AddModelError($"{prefix}.{nameof(prize.ImageUrl)}", "Chỉ chấp nhận đường dẫn nội bộ hoặc HTTPS.");
            }

            if (!Regex.IsMatch(prize.Icon, "^bi-[a-z0-9-]{2,40}$"))
                ModelState.AddModelError($"{prefix}.{nameof(prize.Icon)}", "Tên icon không hợp lệ.");
        }
    }

    private static ChristmasWheelProgram ToProgram(
        ChristmasWheelProgramEditViewModel model,
        ChristmasWheelProgram? existing) =>
        new()
        {
            Id = existing?.Id,
            Name = model.Name.Trim(),
            Description = model.Description.Trim(),
            StartsAtUtc = ToUtc(model.StartsAtLocal),
            EndsAtUtc = ToUtc(model.EndsAtLocal),
            IsActive = model.IsActive,
            DailySpinsPerUser = model.DailySpinsPerUser,
            MaximumSpinsPerUser = model.MaximumSpinsPerUser,
            RequireLogin = model.RequireLogin,
            ShowRemainingPrizes = model.ShowRemainingPrizes,
            CreatedAtUtc = existing?.CreatedAtUtc ?? DateTime.UtcNow,
            UpdatedAtUtc = existing?.UpdatedAtUtc ?? DateTime.UtcNow,
            Prizes = model.Prizes.Select(prize => new ChristmasWheelPrize
            {
                Id = string.IsNullOrWhiteSpace(prize.Id)
                    ? Guid.NewGuid().ToString("N")
                    : prize.Id,
                Name = prize.Name.Trim(),
                Description = prize.Description.Trim(),
                ImageUrl = prize.ImageUrl.Trim(),
                Icon = prize.Icon.Trim(),
                RewardType = prize.RewardType,
                VoucherTemplateId = prize.VoucherTemplateId,
                ProbabilityBasisPoints = (int)(prize.ProbabilityPercent * 100m),
                InitialQuantity = prize.RewardType == ChristmasWheelRewardTypes.NoPrize
                    ? null
                    : prize.InitialQuantity,
                RemainingQuantity = prize.RemainingQuantity,
                IsActive = prize.IsActive,
                VoucherDiscountValue = prize.VoucherDiscountValue,
                MinimumOrderAmount = prize.MinimumOrderAmount,
                MaximumDiscountAmount = prize.MaximumDiscountAmount,
                VoucherValidityDays = prize.VoucherValidityDays
            }).ToList()
        };

    private static ChristmasWheelProgramEditViewModel ToEditViewModel(
        ChristmasWheelProgram program) =>
        new()
        {
            Id = program.Id,
            Name = program.Name,
            Description = program.Description,
            StartsAtLocal = ToVietnamLocal(program.StartsAtUtc),
            EndsAtLocal = ToVietnamLocal(program.EndsAtUtc),
            IsActive = program.IsActive,
            DailySpinsPerUser = program.DailySpinsPerUser,
            MaximumSpinsPerUser = program.MaximumSpinsPerUser,
            RequireLogin = program.RequireLogin,
            ShowRemainingPrizes = program.ShowRemainingPrizes,
            ExpectedUpdatedAtTicks = program.UpdatedAtUtc.Ticks,
            Prizes = program.Prizes.Select(prize => new ChristmasWheelPrizeEditViewModel
            {
                Id = prize.Id,
                Name = prize.Name,
                Description = prize.Description,
                ImageUrl = prize.ImageUrl,
                Icon = prize.Icon,
                RewardType = prize.RewardType,
                VoucherTemplateId = prize.VoucherTemplateId,
                ProbabilityPercent = prize.ProbabilityBasisPoints / 100m,
                InitialQuantity = prize.InitialQuantity,
                RemainingQuantity = prize.RemainingQuantity,
                IsActive = prize.IsActive,
                VoucherDiscountValue = prize.VoucherDiscountValue,
                MinimumOrderAmount = prize.MinimumOrderAmount,
                MaximumDiscountAmount = prize.MaximumDiscountAmount,
                VoucherValidityDays = prize.VoucherValidityDays
            }).ToList()
        };

    private async Task PopulateVoucherOptionsAsync(
        ChristmasWheelProgramEditViewModel model)
    {
        var now = DateTime.UtcNow;
        var vouchers = await _voucherService.GetAllAsync();
        model.AvailableVouchers = vouchers
            .Where(voucher =>
                voucher.IsActive &&
                voucher.StartsAtUtc <= now &&
                voucher.EndsAtUtc > now &&
                voucher.PerUserLimit > 0 &&
                (!voucher.UsageLimit.HasValue ||
                 voucher.UsedCount < voucher.UsageLimit) &&
                (IsVoucherCompatible(
                     ChristmasWheelRewardTypes.VoucherPercentage,
                     voucher.DiscountType) ||
                 IsVoucherCompatible(
                     ChristmasWheelRewardTypes.VoucherAmount,
                     voucher.DiscountType)) &&
                voucher.DiscountValue > 0 &&
                (voucher.DiscountType is not ("Percentage" or "Percent") ||
                 voucher.DiscountValue <= 100))
            .OrderBy(voucher => voucher.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsVoucherCompatible(
        string rewardType,
        string discountType) =>
        rewardType == ChristmasWheelRewardTypes.VoucherPercentage
            ? discountType is "Percentage" or "Percent"
            : rewardType == ChristmasWheelRewardTypes.VoucherAmount &&
              discountType is "FixedAmount" or "Amount";

    private static DateTime ToUtc(DateTime localVietnamTime) =>
        DateTime.SpecifyKind(
            localVietnamTime.Subtract(VietnamUtcOffset),
            DateTimeKind.Utc);

    private static DateTime ToVietnamLocal(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).Add(VietnamUtcOffset);

    private static bool IsSafeImageUrl(string imageUrl)
    {
        var value = imageUrl.Trim();
        if (value.StartsWith("/", StringComparison.Ordinal) &&
            !value.StartsWith("//", StringComparison.Ordinal) &&
            !value.Contains('\\'))
        {
            return !value.Split('/').Contains("..", StringComparer.Ordinal);
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               uri.Scheme == Uri.UriSchemeHttps;
    }
}
