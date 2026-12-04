using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models;

[BsonIgnoreExtraElements]
public sealed class FlashSale
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("startsAtUtc")]
    public DateTime StartsAtUtc { get; set; }

    [BsonElement("endsAtUtc")]
    public DateTime EndsAtUtc { get; set; }

    [BsonElement("sortOrder")]
    public int SortOrder { get; set; }

    [BsonElement("isActive")]
    public bool IsActive { get; set; } = true;

    [BsonElement("items")]
    public List<FlashSaleItem> Items { get; set; } = new();

    [BsonElement("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [BsonElement("updatedAt")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

[BsonIgnoreExtraElements]
public sealed class FlashSaleItem
{
    [BsonElement("bookId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string BookId { get; set; } = string.Empty;

    [BsonElement("flashPrice")]
    public decimal FlashPrice { get; set; }

    [BsonElement("maximumQuantity")]
    [BsonIgnoreIfNull]
    public int? MaximumQuantity { get; set; }

    [BsonElement("soldQuantity")]
    public int SoldQuantity { get; set; }

    [BsonElement("sortOrder")]
    public int SortOrder { get; set; }

    [BsonElement("isActive")]
    public bool IsActive { get; set; } = true;
}
