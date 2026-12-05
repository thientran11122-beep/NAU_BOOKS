
using System.ComponentModel.DataAnnotations;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public class Event
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập tên sự kiện.")]
        [StringLength(120)]
        [BsonElement("title")]
        public string Title { get; set; } = string.Empty;

        [BsonElement("slug")]
        [BsonIgnoreIfNull]
        public string? Slug { get; set; }

        [BsonElement("sortOrder")]
        public int SortOrder { get; set; }

        [StringLength(600)]
        [BsonElement("description")]
        public string Description { get; set; } = string.Empty;

        [StringLength(12000)]
        [BsonElement("content")]
        public string Content { get; set; } = string.Empty;

        [BsonElement("imageUrl")]
        [ValidateNever]
        public string ImageUrl { get; set; } = string.Empty;

        [BsonElement("location")]
        public string Location { get; set; } = string.Empty;

        [BsonElement("startDate")]
        public DateTime StartDate { get; set; }

        [BsonElement("endDate")]
        public DateTime EndDate { get; set; }

        [BsonElement("registrationUrl")]
        public string RegistrationUrl { get; set; } = string.Empty;

        [BsonElement("isActive")]
        public bool IsActive { get; set; } = true;

        [BsonElement("popupEnabled")]
        public bool PopupEnabled { get; set; }

        [BsonElement("promotionBookIds")]
        public List<string> PromotionBookIds { get; set; } = new();

        [BsonElement("promotionVoucherIds")]
        public List<string> PromotionVoucherIds { get; set; } = new();

        [BsonElement("homepageBannerIds")]
        public List<string> HomepageBannerIds { get; set; } = new();

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [BsonElement("updatedAt")]
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
