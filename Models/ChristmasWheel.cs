using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Models;

public static class ChristmasWheelRewardTypes
{
    public const string Physical = "Physical";
    public const string VoucherPercentage = "VoucherPercentage";
    public const string VoucherAmount = "VoucherAmount";
    public const string NoPrize = "NoPrize";
}

[BsonIgnoreExtraElements]
public sealed class ChristmasWheelProgram
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("description")]
    public string Description { get; set; } = string.Empty;

    [BsonElement("startsAtUtc")]
    public DateTime StartsAtUtc { get; set; }

    [BsonElement("endsAtUtc")]
    public DateTime EndsAtUtc { get; set; }

    [BsonElement("isActive")]
    public bool IsActive { get; set; }

    [BsonElement("dailySpinsPerUser")]
    public int DailySpinsPerUser { get; set; } = 1;

    [BsonElement("maximumSpinsPerUser")]
    public int MaximumSpinsPerUser { get; set; }

    [BsonElement("requireLogin")]
    public bool RequireLogin { get; set; } = true;

    [BsonElement("showRemainingPrizes")]
    public bool ShowRemainingPrizes { get; set; }

    [BsonElement("prizes")]
    public List<ChristmasWheelPrize> Prizes { get; set; } = new();

    [BsonElement("createdAtUtc")]
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [BsonElement("updatedAtUtc")]
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    [BsonElement("spinSequence")]
    public long SpinSequence { get; set; }
}

public sealed class ChristmasWheelPrize
{
    [BsonElement("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("description")]
    public string Description { get; set; } = string.Empty;

    [BsonElement("imageUrl")]
    public string ImageUrl { get; set; } = string.Empty;

    [BsonElement("icon")]
    public string Icon { get; set; } = "bi-gift";

    [BsonElement("rewardType")]
    public string RewardType { get; set; } = ChristmasWheelRewardTypes.Physical;

    [BsonElement("probabilityBasisPoints")]
    public int ProbabilityBasisPoints { get; set; }

    [BsonElement("initialQuantity")]
    public int? InitialQuantity { get; set; }

    [BsonElement("remainingQuantity")]
    public int? RemainingQuantity { get; set; }

    [BsonElement("isActive")]
    public bool IsActive { get; set; } = true;

    [BsonElement("voucherDiscountValue")]
    public decimal? VoucherDiscountValue { get; set; }

    [BsonElement("voucherTemplateId")]
    [BsonRepresentation(BsonType.ObjectId)]
    [BsonIgnoreIfNull]
    public string? VoucherTemplateId { get; set; }

    [BsonElement("minimumOrderAmount")]
    public decimal MinimumOrderAmount { get; set; }

    [BsonElement("maximumDiscountAmount")]
    public decimal? MaximumDiscountAmount { get; set; }

    [BsonElement("voucherValidityDays")]
    public int VoucherValidityDays { get; set; } = 30;
}

[BsonIgnoreExtraElements]
public sealed class ChristmasWheelSpin
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }

    [BsonElement("programId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string ProgramId { get; set; } = string.Empty;

    [BsonElement("playerKey")]
    public string PlayerKey { get; set; } = string.Empty;

    [BsonElement("userId")]
    [BsonRepresentation(BsonType.ObjectId)]
    [BsonIgnoreIfNull]
    public string? UserId { get; set; }

    [BsonElement("requestId")]
    public string RequestId { get; set; } = string.Empty;

    [BsonElement("dayKey")]
    public string DayKey { get; set; } = string.Empty;

    [BsonElement("prizeId")]
    public string? PrizeId { get; set; }

    [BsonElement("prizeName")]
    public string PrizeName { get; set; } = string.Empty;

    [BsonElement("prizeDescription")]
    public string PrizeDescription { get; set; } = string.Empty;

    [BsonElement("segments")]
    public List<ChristmasWheelSegmentViewModel> Segments { get; set; } = new();

    [BsonElement("rewardType")]
    public string RewardType { get; set; } = ChristmasWheelRewardTypes.NoPrize;

    [BsonElement("voucherId")]
    [BsonRepresentation(BsonType.ObjectId)]
    [BsonIgnoreIfNull]
    public string? VoucherId { get; set; }

    [BsonElement("voucherCode")]
    [BsonIgnoreIfNull]
    public string? VoucherCode { get; set; }

    [BsonElement("status")]
    public string Status { get; set; } = "NoPrize";

    [BsonElement("spunAtUtc")]
    public DateTime SpunAtUtc { get; set; } = DateTime.UtcNow;

    [BsonElement("fulfilledAtUtc")]
    [BsonIgnoreIfNull]
    public DateTime? FulfilledAtUtc { get; set; }

    [BsonElement("fulfilledByUserId")]
    [BsonRepresentation(BsonType.ObjectId)]
    [BsonIgnoreIfNull]
    public string? FulfilledByUserId { get; set; }

    [BsonElement("fulfillmentNotes")]
    public string FulfillmentNotes { get; set; } = string.Empty;
}

[BsonIgnoreExtraElements]
public sealed class ChristmasWheelDailyUsage
{
    [BsonId]
    public string Id { get; set; } = string.Empty;

    [BsonElement("programId")]
    public string ProgramId { get; set; } = string.Empty;

    [BsonElement("playerKey")]
    public string PlayerKey { get; set; } = string.Empty;

    [BsonElement("dayKey")]
    public string DayKey { get; set; } = string.Empty;

    [BsonElement("usedCount")]
    public int UsedCount { get; set; }
}

[BsonIgnoreExtraElements]
public sealed class ChristmasWheelPlayerState
{
    [BsonId]
    public string Id { get; set; } = string.Empty;

    [BsonElement("programId")]
    public string ProgramId { get; set; } = string.Empty;

    [BsonElement("playerKey")]
    public string PlayerKey { get; set; } = string.Empty;

    [BsonElement("totalSpinsUsed")]
    public int TotalSpinsUsed { get; set; }

    [BsonElement("bonusTurns")]
    public int BonusTurns { get; set; }

    [BsonElement("updatedAtUtc")]
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

[BsonIgnoreExtraElements]
public sealed class ChristmasWheelTurnGrant
{
    [BsonId]
    public string Id { get; set; } = string.Empty;

    [BsonElement("programId")]
    public string ProgramId { get; set; } = string.Empty;

    [BsonElement("playerKey")]
    public string PlayerKey { get; set; } = string.Empty;

    [BsonElement("userId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string UserId { get; set; } = string.Empty;

    [BsonElement("turns")]
    public int Turns { get; set; }

    [BsonElement("grantedByUserId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string GrantedByUserId { get; set; } = string.Empty;

    [BsonElement("reason")]
    public string Reason { get; set; } = string.Empty;

    [BsonElement("createdAtUtc")]
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
