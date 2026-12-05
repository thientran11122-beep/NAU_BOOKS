
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public class Cart
    {
        // ID giỏ hàng
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        // ID tài khoản sở hữu giỏ hàng
        [BsonElement("userId")]
        [BsonRepresentation(BsonType.ObjectId)]
        public string UserId { get; set; } = string.Empty;

        // Danh sách sách trong giỏ
        [BsonElement("items")]
        public List<CartItem> Items { get; set; } = new();

        [BsonElement("appliedVoucherCode")]
        [BsonIgnoreIfNull]
        public string? AppliedVoucherCode { get; set; }

        // Ngày cập nhật giỏ hàng
        [BsonElement("updatedAt")]
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
