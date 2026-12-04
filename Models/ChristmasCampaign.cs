using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models;

[BsonIgnoreExtraElements]
public sealed class ChristmasCampaign
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("displayTitle")]
    public string DisplayTitle { get; set; } = string.Empty;

    [BsonElement("shortDescription")]
    public string ShortDescription { get; set; } = string.Empty;

    [BsonElement("heroBanners")]
    public List<string> HeroBanners { get; set; } = new();

    [BsonElement("decorationImageUrl")]
    [BsonIgnoreIfNull]
    public string? DecorationImageUrl { get; set; }

    [BsonElement("promotionBannerUrl")]
    [BsonIgnoreIfNull]
    public string? PromotionBannerUrl { get; set; }

    [BsonElement("startsAtUtc")]
    public DateTime StartsAtUtc { get; set; }

    [BsonElement("endsAtUtc")]
    public DateTime EndsAtUtc { get; set; }

    [BsonElement("isActive")]
    public bool IsActive { get; set; } = true;

    [BsonElement("sortOrder")]
    public int SortOrder { get; set; }

    [BsonElement("productDisplayLimit")]
    [BsonIgnoreIfNull]
    public int? ProductDisplayLimit { get; set; }

    [BsonElement("categories")]
    public List<ChristmasCategory> Categories { get; set; } = new();

    [BsonElement("products")]
    public List<ChristmasProductReference> Products { get; set; } = new();

    [BsonElement("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [BsonElement("updatedAt")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

[BsonIgnoreExtraElements]
public sealed class ChristmasCategory
{
    [BsonElement("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("imageUrl")]
    [BsonIgnoreIfNull]
    public string? ImageUrl { get; set; }

    [BsonElement("bookCategoryId")]
    [BsonIgnoreIfNull]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? BookCategoryId { get; set; }

    [BsonElement("sortOrder")]
    public int SortOrder { get; set; }

    [BsonElement("isActive")]
    public bool IsActive { get; set; } = true;
}

[BsonIgnoreExtraElements]
public sealed class ChristmasProductReference
{
    [BsonElement("bookId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string BookId { get; set; } = string.Empty;

    [BsonElement("christmasCategoryId")]
    [BsonIgnoreIfNull]
    public string? ChristmasCategoryId { get; set; }

    [BsonElement("isFeatured")]
    public bool IsFeatured { get; set; }

    [BsonElement("sortOrder")]
    public int SortOrder { get; set; }
}
