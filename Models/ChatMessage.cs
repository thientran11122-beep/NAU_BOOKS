
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public class ChatMessage
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        public string ConversationId { get; set; } = string.Empty;

        public string SenderId { get; set; } = string.Empty;

        public string SenderName { get; set; } = string.Empty;

        // Customer hoặc Admin
        public string SenderType { get; set; } = "Customer";

        public string Content { get; set; } = string.Empty;

        public DateTime SentAt { get; set; } = DateTime.UtcNow;

        public bool IsRead { get; set; } = false;
    }
}
