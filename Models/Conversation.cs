
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public class Conversation
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        [BsonElement("VisitorKey")]
        public string VisitorTokenHash { get; set; } = string.Empty;

        public string CustomerName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string Phone { get; set; } = string.Empty;

        public string LastMessage { get; set; } = string.Empty;

        public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;

        public string Status { get; set; } = "Open";

        public int UnreadByAdmin { get; set; } = 0;

        public int UnreadByCustomer { get; set; } = 0;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
