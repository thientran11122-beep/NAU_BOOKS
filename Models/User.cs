
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models
{
    [BsonIgnoreExtraElements]
    public class User
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string? Id { get; set; }

        public string FullName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string NormalizedEmail { get; set; } = string.Empty;

        public string Phone { get; set; } = string.Empty;

        // Chỉ lưu mật khẩu đã được mã hóa
        public string PasswordHash { get; set; } = string.Empty;

        public string Role { get; set; } = "Customer";

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Dữ liệu phục vụ khôi phục mật khẩu
        public string? PasswordResetTokenHash { get; set; }

        public DateTime? PasswordResetTokenExpiry { get; set; }

        // Thông tin hồ sơ cá nhân
        public string Gender { get; set; } = string.Empty;

        public DateTime? DateOfBirth { get; set; }

        public string AvatarUrl { get; set; } = string.Empty;

        [BsonElement("membershipTierKey")]
        public string MembershipTierKey { get; set; } = "bronze";

        [BsonElement("membershipTierAchievedAtUtc")]
        public DateTime? MembershipTierAchievedAtUtc { get; set; }

        [BsonElement("membershipCompletedOrderCount")]
        public int MembershipCompletedOrderCount { get; set; }

        [BsonElement("membershipTierInitialized")]
        public bool MembershipTierInitialized { get; set; }

        [BsonElement("membershipCelebrationPending")]
        public bool MembershipCelebrationPending { get; set; }

        [BsonElement("membershipCelebrationTierKey")]
        public string? MembershipCelebrationTierKey { get; set; }

        public List<CustomerAddress> Addresses { get; set; } = new();

        public InvoiceInformation? InvoiceInformation { get; set; }

        // Trạng thái tài khoản
        [BsonElement("isLocked")]
        public bool IsLocked { get; set; } = false;

        [BsonElement("lockedAt")]
        public DateTime? LockedAt { get; set; }

        [BsonElement("lockReason")]
        public string LockReason { get; set; } = string.Empty;
    }
}
