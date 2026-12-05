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

        [BsonElement("cashOnDeliveryEnabled")]
        public bool CashOnDeliveryEnabled { get; set; } = true;

        [BsonElement("bankTransferEnabled")]
        public bool BankTransferEnabled { get; set; }

        [BsonElement("bankName")]
        public string BankName { get; set; } = "MB Bank";

        [BsonElement("bankCode")]
        public string BankCode { get; set; } = "MB";

        [BsonElement("bankBin")]
        public string BankBin { get; set; } = "970422";

        [BsonElement("bankAccountNumber")]
        public string BankAccountNumber { get; set; } = "9128052006";

        [BsonElement("bankAccountName")]
        public string BankAccountName { get; set; } = "TRAN VAN THIEN";

        [BsonElement("bankTransferContentTemplate")]
        public string BankTransferContentTemplate { get; set; } = "NAUBOOKS {OrderCode}";

        [BsonElement("vietQrUseOfficialApi")]
        public bool VietQrUseOfficialApi { get; set; } = true;

        [BsonElement("momoEnabled")]
        public bool MoMoEnabled { get; set; }

        [BsonElement("momoQrImageUrl")]
        public string MoMoQrImageUrl { get; set; } = string.Empty;

        [BsonElement("momoRecipientName")]
        public string MoMoRecipientName { get; set; } = "TRAN VAN THIEN";

        [BsonElement("zaloPayEnabled")]
        public bool ZaloPayEnabled { get; set; }

        [BsonElement("zaloPayQrImageUrl")]
        public string ZaloPayQrImageUrl { get; set; } = string.Empty;

        [BsonElement("zaloPayRecipientName")]
        public string ZaloPayRecipientName { get; set; } = "TRAN VAN THIEN";

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
