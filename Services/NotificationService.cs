using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public class NotificationService
    {
        private readonly IMongoCollection<Notification> _notifications;

        public NotificationService(MongoDbService mongoDb)
        {
            _notifications = mongoDb.Database
                .GetCollection<Notification>("notifications");
        }

        // Tạo thông báo khi đơn hàng thay đổi trạng thái
        public async Task CreateOrderStatusNotificationAsync(Order order)
        {
            var userId = order.OwnerId;
            if (string.IsNullOrWhiteSpace(userId))
                return;

            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _))
                return;

            var title = order.Status switch
            {
                "Đã xác nhận" => "Đơn hàng đã được xác nhận",
                "Đang giao hàng" => "Đơn hàng đang được giao",
                "Đã giao hàng" => "Đơn hàng đã giao thành công",
                "Đã hủy" => "Đơn hàng đã bị hủy",
                _ => "Cập nhật đơn hàng"
            };

            var message = $"Đơn hàng {order.OrderCode}: {order.Status}.";

            var notification = new Notification
            {
                UserId = userId,
                Title = title,
                Message = message,
                Type = "Order",
                OrderId = order.Id,
                OrderCode = order.OrderCode,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            };

            await _notifications.InsertOneAsync(notification);
        }

        public Task CreateMembershipUpgradeNotificationAsync(
            string userId,
            MembershipTier tier,
            CancellationToken cancellationToken = default)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _))
                throw new ArgumentException("Mã thành viên không hợp lệ.", nameof(userId));

            var benefits = (tier.Benefits ?? new List<MembershipBenefit>())
                .Where(benefit => benefit.Enabled &&
                                  !string.IsNullOrWhiteSpace(benefit.Name))
                .Select(benefit => benefit.Name.Trim())
                .Take(3);
            var message = $"Chúc mừng bạn đã đạt hạng {tier.Name}.";
            var benefitNames = string.Join(", ", benefits);
            if (!string.IsNullOrWhiteSpace(benefitNames))
                message += $" Quyền lợi mới: {benefitNames}.";

            return _notifications.InsertOneAsync(
                new Notification
                {
                    UserId = userId,
                    Title = $"Chúc mừng bạn đạt hạng {tier.Name}!",
                    Message = message,
                    Type = "Membership",
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow
                },
                cancellationToken: cancellationToken);
        }

        public Task CreateBirthdayVoucherNotificationAsync(
            string userId,
            string voucherCode,
            CancellationToken cancellationToken = default)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(userId, out _))
                throw new ArgumentException("Mã thành viên không hợp lệ.", nameof(userId));

            return _notifications.InsertOneAsync(
                new Notification
                {
                    UserId = userId,
                    Title = "Ưu đãi sinh nhật NAU BOOKS",
                    Message = $"Chúc mừng sinh nhật! Voucher dành riêng cho bạn: {voucherCode}.",
                    Type = "Membership",
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow
                },
                cancellationToken: cancellationToken);
        }

        // Lấy thông báo mới nhất của khách hàng
        public async Task<List<Notification>> GetLatestAsync(
            string userId,
            int limit = 10)
        {
            return await _notifications
                .Find(x => x.UserId == userId)
                .SortByDescending(x => x.CreatedAt)
                .Limit(limit)
                .ToListAsync();
        }

        // Đếm thông báo chưa đọc
        public async Task<int> GetUnreadCountAsync(string userId)
        {
            return (int)await _notifications.CountDocumentsAsync(
                x => x.UserId == userId && !x.IsRead);
        }

        // Đánh dấu một thông báo đã đọc
        public async Task<bool> MarkAsReadAsync(
            string userId,
            string notificationId)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(notificationId, out _))
                return false;

            var result = await _notifications.UpdateOneAsync(
                x => x.Id == notificationId &&
                     x.UserId == userId,
                Builders<Notification>.Update.Set(x => x.IsRead, true));

            return result.MatchedCount > 0;
        }

        // Đánh dấu tất cả thông báo đã đọc
        public async Task MarkAllAsReadAsync(string userId)
        {
            await _notifications.UpdateManyAsync(
                x => x.UserId == userId && !x.IsRead,
                Builders<Notification>.Update.Set(x => x.IsRead, true));
        }
    }
}