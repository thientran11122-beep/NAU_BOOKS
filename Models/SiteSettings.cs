using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public sealed class SiteSettings
    {
        public const string DocumentId = "000000000000000000000001";

        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; } = DocumentId;

        public string WebsiteName { get; set; } = string.Empty;

        public string Slogan { get; set; } = string.Empty;

        public string LogoUrl { get; set; } = string.Empty;

        public string FaviconUrl { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public string Hotline { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string Address { get; set; } = string.Empty;

        public string WorkingHours { get; set; } = string.Empty;

        public string FacebookUrl { get; set; } = string.Empty;

        public string ZaloUrl { get; set; } = string.Empty;

        public string TikTokUrl { get; set; } = string.Empty;

        public string FooterText { get; set; } = string.Empty;

        public decimal ShippingFee { get; set; }

        public decimal MinimumOrderValue { get; set; }

        public bool MaintenanceMode { get; set; }

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
