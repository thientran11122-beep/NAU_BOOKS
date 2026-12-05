using System.ComponentModel.DataAnnotations;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels;

public sealed class ChristmasWheelPageViewModel
{
    public ChristmasWheelProgram? Program { get; set; }
    public IReadOnlyList<ChristmasWheelPrize> Prizes { get; set; } =
        Array.Empty<ChristmasWheelPrize>();
    public IReadOnlyList<ChristmasWheelSegmentViewModel> WheelSegments { get; set; } =
        Array.Empty<ChristmasWheelSegmentViewModel>();
    public IReadOnlyList<ChristmasWheelSpin> History { get; set; } =
        Array.Empty<ChristmasWheelSpin>();
    public bool IsAuthenticated { get; set; }
    public bool LoginRequired { get; set; }
    public bool IsGuest { get; set; }
    public string PlayerName { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public string? LoginUrl { get; set; }
    public string? StatusMessage { get; set; }
    public int RemainingTurns { get; set; }
    public int BonusTurns { get; set; }
    public string RequestId { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime ServerNowUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ChristmasWheelSpinRequest
{
    [Required]
    [RegularExpression("^[a-fA-F0-9]{32}$")]
    public string RequestId { get; set; } = string.Empty;
}

public sealed class ChristmasWheelSpinResult
{
    public bool Success { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string? SpinId { get; init; }
    public string? PrizeId { get; init; }
    public string? PrizeName { get; init; }
    public string? PrizeDescription { get; init; }
    public string? RewardType { get; init; }
    public string? VoucherCode { get; init; }
    public int RemainingTurns { get; init; }
    public bool IsDuplicateRequest { get; init; }
    public string? LoginUrl { get; init; }
    public IReadOnlyList<ChristmasWheelSegmentViewModel> Segments { get; init; } =
        Array.Empty<ChristmasWheelSegmentViewModel>();
}

public sealed class ChristmasWheelSegmentViewModel
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Icon { get; init; } = "bi-gift";
    public string ImageUrl { get; init; } = string.Empty;
    public int Weight { get; init; }
}

public sealed class ChristmasWheelAdminIndexViewModel
{
    public IReadOnlyList<ChristmasWheelProgram> Programs { get; set; } =
        Array.Empty<ChristmasWheelProgram>();
}

public sealed class ChristmasWheelProgramEditViewModel
{
    public string? Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [StringLength(1000)]
    public string Description { get; set; } = string.Empty;

    [Required]
    public DateTime StartsAtLocal { get; set; }

    [Required]
    public DateTime EndsAtLocal { get; set; }

    public bool IsActive { get; set; }

    [Range(1, 100)]
    public int DailySpinsPerUser { get; set; } = 1;

    [Range(0, 100000)]
    public int MaximumSpinsPerUser { get; set; }

    public bool RequireLogin { get; set; } = true;
    public bool ShowRemainingPrizes { get; set; }
    public long ExpectedUpdatedAtTicks { get; set; }
    public IReadOnlyList<Voucher> AvailableVouchers { get; set; } =
        Array.Empty<Voucher>();
    public List<ChristmasWheelPrizeEditViewModel> Prizes { get; set; } = new();
}

public sealed class ChristmasWheelPrizeEditViewModel
{
    public string? Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string Description { get; set; } = string.Empty;

    [StringLength(500)]
    public string ImageUrl { get; set; } = string.Empty;

    [StringLength(40)]
    public string Icon { get; set; } = "bi-gift";

    [Required]
    public string RewardType { get; set; } = ChristmasWheelRewardTypes.Physical;

    [Range(typeof(decimal), "0", "100")]
    public decimal ProbabilityPercent { get; set; }

    [Range(0, 1000000)]
    public int? InitialQuantity { get; set; }

    public int? RemainingQuantity { get; set; }
    public bool IsActive { get; set; } = true;

    [Range(typeof(decimal), "0", "100")]
    public decimal? VoucherDiscountValue { get; set; }

    public string? VoucherTemplateId { get; set; }

    [Range(typeof(decimal), "0", "1000000000")]
    public decimal MinimumOrderAmount { get; set; }

    [Range(typeof(decimal), "0", "1000000000")]
    public decimal? MaximumDiscountAmount { get; set; }

    [Range(1, 365)]
    public int VoucherValidityDays { get; set; } = 30;
}

public sealed class ChristmasWheelWinnersViewModel
{
    public IReadOnlyList<ChristmasWheelProgram> Programs { get; set; } =
        Array.Empty<ChristmasWheelProgram>();
    public IReadOnlyList<ChristmasWheelWinnerEntryViewModel> Winners { get; set; } =
        Array.Empty<ChristmasWheelWinnerEntryViewModel>();
    public string? ProgramId { get; set; }
    public int Page { get; set; } = 1;
    public int TotalPages { get; set; }
}

public sealed class ChristmasWheelWinnerEntryViewModel
{
    public ChristmasWheelSpin Spin { get; set; } = new();
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
}
