using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models;

[BsonIgnoreExtraElements]
public sealed class MembershipChangeHistory
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }

    [BsonElement("userId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string UserId { get; set; } = string.Empty;

    [BsonElement("previousTierKey")]
    public string PreviousTierKey { get; set; } = string.Empty;

    [BsonElement("previousTierName")]
    public string PreviousTierName { get; set; } = string.Empty;

    [BsonElement("newTierKey")]
    public string NewTierKey { get; set; } = string.Empty;

    [BsonElement("newTierName")]
    public string NewTierName { get; set; } = string.Empty;

    [BsonElement("completedOrderCount")]
    public int CompletedOrderCount { get; set; }

    [BsonElement("reason")]
    public string Reason { get; set; } = string.Empty;

    [BsonElement("orderId")]
    [BsonRepresentation(BsonType.ObjectId)]
    [BsonIgnoreIfNull]
    public string? OrderId { get; set; }

    [BsonElement("changedAtUtc")]
    public DateTime ChangedAtUtc { get; set; } = DateTime.UtcNow;
}
