
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public class OrderItem
    {
        [BsonElement("bookId")]
        [BsonRepresentation(BsonType.ObjectId)]
        public string BookId { get; set; } = string.Empty;

        [BsonElement("categoryId")]
        [BsonRepresentation(BsonType.ObjectId)]
        [BsonIgnoreIfNull]
        public string? CategoryId { get; set; }

        [BsonElement("book")]
        [BsonRepresentation(BsonType.ObjectId)]
        [BsonIgnoreIfNull]
        public string? LegacyBookId
        {
            get => null;
            set
            {
                if (string.IsNullOrWhiteSpace(BookId))
                    BookId = value ?? string.Empty;
            }
        }

        [BsonElement("title")]
        public string Title { get; set; } = string.Empty;

        [BsonElement("author")]
        public string Author { get; set; } = string.Empty;

        [BsonElement("imageUrl")]
        public string ImageUrl { get; set; } = string.Empty;

        [BsonElement("image")]
        [BsonIgnoreIfNull]
        public string? LegacyImageUrl
        {
            get => null;
            set
            {
                if (string.IsNullOrWhiteSpace(ImageUrl))
                    ImageUrl = value ?? string.Empty;
            }
        }

        [BsonElement("price")]
        public decimal Price { get; set; }

        [BsonElement("quantity")]
        public int Quantity { get; set; }

        [BsonElement("flashSaleId")]
        [BsonRepresentation(BsonType.ObjectId)]
        [BsonIgnoreIfNull]
        public string? FlashSaleId { get; set; }

        [BsonElement("flashSaleName")]
        [BsonIgnoreIfNull]
        public string? FlashSaleName { get; set; }

        [BsonIgnore]
        public decimal Subtotal => Price * Quantity;
    }
}
