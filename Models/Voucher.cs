using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models;

[BsonIgnoreExtraElements]
public sealed class Voucher
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }

    [BsonElement("code")]
    public string Code { get; set; } = string.Empty;

    [BsonElement("normalizedCode")]
    public string NormalizedCode { get; set; } = string.Empty;

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("description")]
    public string Description { get; set; } = string.Empty;

    [BsonElement("discountType")]
    public string DiscountType { get; set; } = "Percentage";

    [BsonElement("discountValue")]
    public decimal DiscountValue { get; set; }

    [BsonElement("minimumOrderAmount")]
    public decimal MinimumOrderAmount { get; set; }

    [BsonElement("maximumDiscountAmount")]
    public decimal? MaximumDiscountAmount { get; set; }

    [BsonElement("startsAtUtc")]
    public DateTime StartsAtUtc { get; set; }

    [BsonElement("endsAtUtc")]
    public DateTime EndsAtUtc { get; set; }

    [BsonElement("usageLimit")]
    public int? UsageLimit { get; set; }

    [BsonElement("usedCount")]
    public int UsedCount { get; set; }

    [BsonElement("perUserLimit")]
    public int PerUserLimit { get; set; } = 1;

    [BsonElement("isActive")]
    public bool IsActive { get; set; } = true;

    [BsonElement("isPublic")]
    public bool IsPublic { get; set; } = true;

    [BsonElement("displayGroup")]
    public string DisplayGroup { get; set; } = "Storewide";

    [BsonElement("applicableCategories")]
    public List<string> ApplicableCategories { get; set; } = new();

    [BsonElement("applicableBookIds")]
    public List<string> ApplicableBookIds { get; set; } = new();

    [BsonElement("excludedBookIds")]
    public List<string> ExcludedBookIds { get; set; } = new();

    [BsonElement("applicableUserIds")]
    public List<string> ApplicableUserIds { get; set; } = new();

    [BsonElement("bannerImage")]
    public string? BannerImage { get; set; }

    [BsonElement("displayOrder")]
    public int DisplayOrder { get; set; }

    [BsonElement("membershipGrantKey")]
    [BsonIgnoreIfNull]
    public string? MembershipGrantKey { get; set; }

    [BsonElement("redemptions")]
    public List<VoucherRedemption> Redemptions { get; set; } = new();

    [BsonElement("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [BsonElement("updatedAt")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class VoucherRedemption
{
    [BsonElement("userId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string UserId { get; set; } = string.Empty;

    [BsonElement("orderId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string OrderId { get; set; } = string.Empty;

    [BsonElement("discountAmount")]
    public decimal DiscountAmount { get; set; }

    [BsonElement("redeemedAt")]
    public DateTime RedeemedAt { get; set; }
}
