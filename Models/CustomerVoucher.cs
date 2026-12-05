using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public class CustomerVoucher
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        [BsonElement("userId")]
        [BsonRepresentation(BsonType.ObjectId)]
        public string UserId { get; set; } = string.Empty;

        [BsonElement("voucherId")]
        [BsonRepresentation(BsonType.ObjectId)]
        [BsonIgnoreIfNull]
        public string? VoucherId { get; set; }

        [BsonElement("code")]
        public string Code { get; set; } = string.Empty;

        [BsonElement("title")]
        public string Title { get; set; } = string.Empty;

        [BsonElement("description")]
        public string Description { get; set; } = string.Empty;

        [BsonElement("discountType")]
        public string DiscountType { get; set; } = "Amount";

        [BsonElement("discountValue")]
        public decimal DiscountValue { get; set; }

        [BsonElement("minimumOrderAmount")]
        public decimal MinimumOrderAmount { get; set; }

        [BsonElement("maximumDiscountAmount")]
        public decimal? MaximumDiscountAmount { get; set; }

        [BsonElement("expiresAt")]
        public DateTime? ExpiresAt { get; set; }

        [BsonElement("startsAt")]
        [BsonIgnoreIfNull]
        public DateTime? StartsAt { get; set; }

        [BsonElement("bannerImage")]
        [BsonIgnoreIfNull]
        public string? BannerImage { get; set; }

        [BsonElement("isActive")]
        public bool IsActive { get; set; } = true;

        [BsonElement("redeemedAt")]
        public DateTime? RedeemedAt { get; set; }
    }
}
