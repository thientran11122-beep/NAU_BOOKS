using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models;

[BsonIgnoreExtraElements]
public sealed class BestSellerSettings
{
    [BsonId]
    public string Id { get; set; } = "home";

    [BsonElement("productDisplayLimit")]
    public int ProductDisplayLimit { get; set; } = 8;

    [BsonElement("featuredBooks")]
    public List<BestSellerBookPreference> FeaturedBooks { get; set; } = new();

    [BsonElement("updatedAtUtc")]
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

[BsonIgnoreExtraElements]
public sealed class BestSellerBookPreference
{
    [BsonElement("bookId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string BookId { get; set; } = string.Empty;

    [BsonElement("sortOrder")]
    public int SortOrder { get; set; }
}
