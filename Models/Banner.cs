
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public class Banner
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        [BsonElement("title")]
        public string Title { get; set; } = string.Empty;

        [BsonElement("description")]
        public string Description { get; set; } = string.Empty;

        [BsonElement("imageUrl")]
        [ValidateNever]
        public string ImageUrl { get; set; } = string.Empty;

        [BsonElement("mobileImageUrl")]
        [ValidateNever]
        public string MobileImageUrl { get; set; } = string.Empty;

        [BsonElement("linkUrl")]
        public string LinkUrl { get; set; } = string.Empty;

        [BsonElement("position")]
        public string Position { get; set; } = "hero";

        [BsonElement("sortOrder")]
        public int SortOrder { get; set; } = 0;

        [BsonElement("isActive")]
        public bool IsActive { get; set; } = true;

        [BsonElement("startDate")]
        public DateTime? StartDate { get; set; }

        [BsonElement("endDate")]
        public DateTime? EndDate { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [BsonElement("updatedAt")]
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
