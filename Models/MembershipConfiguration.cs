using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models;

[BsonIgnoreExtraElements]
public sealed class MembershipConfiguration
{
    [BsonId]
    public string Id { get; set; } = "default";

    [BsonElement("allowDowngradeOnInvalidatedOrders")]
    public bool AllowDowngradeOnInvalidatedOrders { get; set; } = true;

    [BsonElement("birthdayVoucherTemplateId")]
    [BsonIgnoreIfNull]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? BirthdayVoucherTemplateId { get; set; }

    [BsonElement("tiers")]
    public List<MembershipTier> Tiers { get; set; } = CreateDefaults();

    public static List<MembershipTier> CreateDefaults() =>
    [
        new MembershipTier
        {
            Key = "bronze",
            Name = "Đồng",
            MinimumOrders = 0,
            MaximumOrders = 2,
            BadgeImage = "/images/membership/bronze.svg",
            Benefits =
            [
                new MembershipBenefit { Name = "Tích lũy đơn hàng", Description = "Đơn giao thành công được tính vào tiến trình thành viên." },
                new MembershipBenefit { Name = "Ưu đãi thành viên", Description = "Nhận thông tin chương trình dành cho khách hàng NAU BOOKS." }
            ]
        },
        new MembershipTier
        {
            Key = "silver",
            Name = "Bạc",
            MinimumOrders = 3,
            MaximumOrders = 9,
            BadgeImage = "/images/membership/silver.svg",
            Benefits =
            [
                new MembershipBenefit { Name = "Ưu đãi hạng Bạc", Description = "Quyền lợi được cấu hình bởi Admin." },
                new MembershipBenefit { Name = "Voucher thành viên", Description = "Voucher được cấp khi Admin cấu hình voucher hợp lệ." }
            ]
        },
        new MembershipTier
        {
            Key = "gold",
            Name = "Vàng",
            MinimumOrders = 10,
            MaximumOrders = 19,
            BadgeImage = "/images/membership/gold.svg",
            Benefits =
            [
                new MembershipBenefit { Name = "Ưu đãi hạng Vàng", Description = "Quyền lợi được cấu hình bởi Admin." },
                new MembershipBenefit { Name = "Voucher thành viên", Description = "Voucher được cấp khi Admin cấu hình voucher hợp lệ." },
                new MembershipBenefit { Name = "Quà tặng đặc biệt", Description = "Liên hệ NAU BOOKS để biết điều kiện nhận quà." }
            ]
        },
        new MembershipTier
        {
            Key = "diamond",
            Name = "Kim Cương",
            MinimumOrders = 20,
            MaximumOrders = null,
            BadgeImage = "/images/membership/diamond.svg",
            Benefits =
            [
                new MembershipBenefit { Name = "Ưu đãi hạng Kim Cương", Description = "Quyền lợi được cấu hình bởi Admin." },
                new MembershipBenefit { Name = "Voucher thành viên", Description = "Voucher được cấp khi Admin cấu hình voucher hợp lệ." },
                new MembershipBenefit { Name = "Quà tặng đặc biệt", Description = "Liên hệ NAU BOOKS để biết điều kiện nhận quà." }
            ]
        }
    ];
}

[BsonIgnoreExtraElements]
public sealed class MembershipTier
{
    [BsonElement("key")]
    public string Key { get; set; } = string.Empty;

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("minimumOrders")]
    public int MinimumOrders { get; set; }

    [BsonElement("maximumOrders")]
    [BsonIgnoreIfNull]
    public int? MaximumOrders { get; set; }

    [BsonElement("badgeImage")]
    public string BadgeImage { get; set; } = string.Empty;

    [BsonElement("voucherTemplateId")]
    [BsonIgnoreIfNull]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? VoucherTemplateId { get; set; }

    [BsonElement("benefits")]
    public List<MembershipBenefit> Benefits { get; set; } = new();
}

[BsonIgnoreExtraElements]
public sealed class MembershipBenefit
{
    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("description")]
    public string Description { get; set; } = string.Empty;

    [BsonElement("enabled")]
    public bool Enabled { get; set; } = true;
}
