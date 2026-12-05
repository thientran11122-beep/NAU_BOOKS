using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers;

[Route("christmas-wheel")]
public sealed class ChristmasWheelController : Controller
{
    private const string GuestCookieName = "NAU_BOOKS.ChristmasWheel";
    private readonly ChristmasWheelService _wheelService;
    private readonly AccountService _accountService;
    private readonly ILogger<ChristmasWheelController> _logger;

    public ChristmasWheelController(
        ChristmasWheelService wheelService,
        AccountService accountService,
        ILogger<ChristmasWheelController> logger)
    {
        _wheelService = wheelService;
        _accountService = accountService;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var now = DateTime.UtcNow;
        var program = await _wheelService.GetDisplayProgramAsync(now);
        var account = await GetCurrentCustomerAsync();
        if (User.Identity?.IsAuthenticated == true && account == null)
        {
            return Forbid();
        }

        var isSignedIn = account?.Id != null;
        var loginRequired = program != null &&
                            !isSignedIn &&
                            RequiresAccount(program);
        var viewModel = new ChristmasWheelPageViewModel
        {
            Program = program,
            IsAuthenticated = isSignedIn,
            LoginRequired = loginRequired,
            PlayerName = account?.FullName ??
                         (loginRequired ? string.Empty : "Khách"),
            AvatarUrl = account?.AvatarUrl,
            ServerNowUtc = now
        };

        if (program == null)
        {
            viewModel.StatusMessage = "Chương trình chưa được Admin cấu hình.";
            return View(viewModel);
        }

        viewModel.Prizes = program.Prizes
            .Where(prize => prize.IsActive)
            .OrderBy(prize => prize.Id, StringComparer.Ordinal)
            .ToList();

        if (loginRequired)
        {
            viewModel.LoginUrl = BuildLoginUrl();
            viewModel.StatusMessage = "Đăng nhập để tham gia và lưu phần thưởng vào tài khoản.";
            return View(viewModel);
        }

        string playerKey;
        if (!isSignedIn)
        {
            var guestToken = GetOrCreateGuestToken();
            viewModel.IsGuest = true;
            playerKey = ChristmasWheelService.CreateGuestPlayerKey(guestToken);
        }
        else
        {
            playerKey = ChristmasWheelService.CreateUserPlayerKey(account!.Id!);
        }

        await PopulatePlayerDataAsync(viewModel, program, playerKey);
        if (!program.IsActive)
            viewModel.StatusMessage = "Chương trình hiện không hoạt động.";
        else if (program.StartsAtUtc > now)
            viewModel.StatusMessage = "Chương trình chưa bắt đầu.";
        else if (program.EndsAtUtc <= now)
            viewModel.StatusMessage = "Chương trình đã kết thúc.";
        else if (viewModel.WheelSegments.Count == 0)
            viewModel.StatusMessage = "Hiện không còn phần thưởng khả dụng.";

        return View(viewModel);
    }

    [AllowAnonymous]
    [HttpPost("spin")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Spin(
        [FromBody] ChristmasWheelSpinRequest request,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(new ChristmasWheelSpinResult
            {
                Code = "invalid_request",
                Message = "Yêu cầu quay không hợp lệ."
            });
        }

        try
        {
            var program = await _wheelService.GetDisplayProgramAsync();
            if (program == null)
            {
                return Conflict(new ChristmasWheelSpinResult
                {
                    Code = "not_active",
                    Message = "Chương trình hiện không hoạt động."
                });
            }

            var account = await GetCurrentCustomerAsync();
            if (User.Identity?.IsAuthenticated == true && account == null)
                return Forbid();

            var userId = account?.Id;
            var playerKey = userId != null
                ? ChristmasWheelService.CreateUserPlayerKey(userId)
                : ChristmasWheelService.CreateGuestPlayerKey(GetOrCreateGuestToken());
            var result = await _wheelService.SpinAsync(
                program,
                playerKey,
                userId,
                request.RequestId,
                cancellationToken);

            if (result.Success)
                return Ok(result);
            if (result.Code == "login_required")
            {
                return Unauthorized(new
                {
                    result.Code,
                    result.Message,
                    LoginUrl = BuildLoginUrl()
                });
            }
            return result.Code == "temporarily_unavailable"
                ? StatusCode(StatusCodes.Status503ServiceUnavailable, result)
                : Conflict(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể xử lý lượt quay Giáng Sinh.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                code = "temporarily_unavailable",
                message = "Vòng quay tạm thời chưa khả dụng. Vui lòng thử lại sau."
            });
        }
    }

    private async Task PopulatePlayerDataAsync(
        ChristmasWheelPageViewModel model,
        ChristmasWheelProgram program,
        string playerKey)
    {
        var dayKey = ChristmasWheelService.GetVietnamDayKey(model.ServerNowUtc);
        var status = await _wheelService.GetPlayerStatusAsync(
            program,
            playerKey,
            dayKey);
        model.RemainingTurns = status.RemainingTurns;
        model.BonusTurns = status.BonusTurns;
        model.WheelSegments = program.Prizes
            .Where(prize =>
                prize.IsActive &&
                prize.ProbabilityBasisPoints > 0 &&
                (prize.RemainingQuantity == null ||
                 prize.RemainingQuantity > 0))
            .OrderBy(prize => prize.Id, StringComparer.Ordinal)
            .Select(ToSegment)
            .ToList();
        model.History = await _wheelService.GetHistoryAsync(
            program.Id!,
            playerKey);
    }

    private async Task<User?> GetCurrentCustomerAsync()
    {
        if (User.Identity?.IsAuthenticated != true)
            return null;

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!MongoDB.Bson.ObjectId.TryParse(userId, out _))
            return null;

        var user = await _accountService.GetByIdAsync(userId!);
        return user is { IsLocked: false } &&
               string.Equals(user.Role, "Customer", StringComparison.OrdinalIgnoreCase)
            ? user
            : null;
    }

    private string BuildLoginUrl()
    {
        var returnUrl = Url.Action(nameof(Index), "ChristmasWheel") ??
                        "/christmas-wheel";
        return Url.Action(
                   "Login",
                   "Account",
                   new { returnUrl }) ??
               $"/Account/Login?returnUrl={Uri.EscapeDataString(returnUrl)}";
    }

    private string GetOrCreateGuestToken()
    {
        if (Request.Cookies.TryGetValue(GuestCookieName, out var existing) &&
            IsValidGuestToken(existing))
        {
            return existing;
        }

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        Response.Cookies.Append(
            GuestCookieName,
            token,
            new CookieOptions
            {
                HttpOnly = true,
                IsEssential = true,
                Secure = Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Path = "/christmas-wheel",
                MaxAge = TimeSpan.FromDays(90)
            });
        return token;
    }

    private static bool IsValidGuestToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length != 43)
            return false;

        try
        {
            return WebEncoders.Base64UrlDecode(token).Length == 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool RequiresAccount(ChristmasWheelProgram program) =>
        program.RequireLogin ||
        program.Prizes.Any(prize =>
            prize.IsActive &&
            prize.ProbabilityBasisPoints > 0 &&
            (prize.RemainingQuantity == null ||
             prize.RemainingQuantity > 0) &&
            prize.RewardType is
                ChristmasWheelRewardTypes.VoucherPercentage or
                ChristmasWheelRewardTypes.VoucherAmount);

    private static ChristmasWheelSegmentViewModel ToSegment(
        ChristmasWheelPrize prize) =>
        new()
        {
            Id = prize.Id,
            Name = prize.Name,
            Icon = prize.Icon,
            ImageUrl = prize.ImageUrl,
            Weight = prize.ProbabilityBasisPoints
        };
}
