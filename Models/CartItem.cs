
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    public class CartItem
    {
        // ID sách trong MongoDB
        [BsonElement("bookId")]
        [BsonRepresentation(BsonType.ObjectId)]
        public string BookId { get; set; } = string.Empty;

        // Số lượng sách
        [BsonElement("quantity")]
        public int Quantity { get; set; } = 1;

        // Ngày thêm vào giỏ
        [BsonElement("addedAt")]
        public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    }
}
