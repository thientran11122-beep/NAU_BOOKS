using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services;

public sealed class OrderPaymentService
{
    private readonly IMongoCollection<Order> _orders;

    public OrderPaymentService(MongoDbService mongoDbService)
    {
        _orders = mongoDbService.Database.GetCollection<Order>("orders");
    }

    public static string GetEffectiveStatus(Order order, DateTime? now = null)
    {
        var currentTime = now ?? DateTime.UtcNow;
        if (order.PaymentMethod != PaymentMethods.CashOnDelivery &&
            order.PaymentStatus == PaymentStatuses.Pending &&
            order.PaymentDetails?.ExpiresAtUtc is DateTime expiresAt &&
            expiresAt > DateTime.UnixEpoch &&
            expiresAt <= currentTime)
        {
            return PaymentStatuses.Expired;
        }

        return string.IsNullOrWhiteSpace(order.PaymentStatus)
            ? PaymentStatuses.Unpaid
            : order.PaymentStatus;
    }

    public async Task<bool> MarkExpiredIfDueAsync(string orderId)
    {
        if (!ObjectId.TryParse(orderId, out _))
            return false;

        var now = DateTime.UtcNow;
        var filter = Builders<Order>.Filter.And(
            Builders<Order>.Filter.Eq(order => order.Id, orderId),
            Builders<Order>.Filter.In(
                order => order.PaymentMethod,
                new[]
                {
                    PaymentMethods.BankTransfer,
                    PaymentMethods.MoMo,
                    PaymentMethods.ZaloPay
                }),
            Builders<Order>.Filter.Eq(
                order => order.PaymentStatus,
                PaymentStatuses.Pending),
            Builders<Order>.Filter.Ne(order => order.Status, "Đã hủy"),
            Builders<Order>.Filter.Lte(
                "paymentDetails.expiresAtUtc",
                now));
        var update = Builders<Order>.Update
            .Set(order => order.PaymentStatus, PaymentStatuses.Expired)
            .Set(order => order.UpdatedAt, now)
            .Push(order => order.PaymentHistory, new PaymentStatusHistoryEntry
            {
                Status = PaymentStatuses.Expired,
                ChangedAtUtc = now,
                ChangedBy = "System",
                Note = "Hết thời hạn thanh toán trực tuyến."
            });

        var result = await _orders.UpdateOneAsync(filter, update);
        return result.ModifiedCount > 0;
    }

    public async Task<(bool Success, string Message, Order? Order)>
        ConfirmManualPaymentAsync(
            string orderId,
            string adminUserId,
            string adminName,
            string? transactionReference,
            string? note)
    {
        if (!ObjectId.TryParse(orderId, out _))
            return (false, "Mã đơn hàng không hợp lệ.", null);

        var order = await _orders
            .Find(existing => existing.Id == orderId)
            .FirstOrDefaultAsync();
        if (order == null)
            return (false, "Không tìm thấy đơn hàng.", null);

        var expectedProvider = order.PaymentMethod switch
        {
            PaymentMethods.BankTransfer => "VietQR",
            PaymentMethods.MoMo => "MoMoPersonalQr",
            PaymentMethods.ZaloPay => "ZaloPayPersonalQr",
            PaymentMethods.CashOnDelivery => "COD",
            _ => null
        };
        if (expectedProvider == null ||
            (order.PaymentMethod != PaymentMethods.CashOnDelivery &&
             order.PaymentDetails?.Provider != expectedProvider))
        {
            return (false, "Phương thức này không hỗ trợ xác nhận thủ công.", order);
        }

        if (order.Status == "Đã hủy")
            return (false, "Không thể xác nhận thanh toán cho đơn đã hủy.", order);

        if (order.PaymentMethod == PaymentMethods.CashOnDelivery &&
            order.Status != "Đã giao hàng")
        {
            return (
                false,
                "Chỉ xác nhận thu tiền COD sau khi đơn đã giao hàng.",
                order);
        }

        var currentStatus = GetEffectiveStatus(order);
        if (currentStatus == PaymentStatuses.Paid ||
            order.PaymentDetails?.PaidAtUtc.HasValue == true)
        {
            return (false, "Giao dịch này đã được xác nhận trước đó.", order);
        }

        var canConfirmStatus = order.PaymentMethod == PaymentMethods.CashOnDelivery
            ? currentStatus == PaymentStatuses.Unpaid
            : currentStatus == PaymentStatuses.Pending ||
              currentStatus == PaymentStatuses.Expired;
        if (!canConfirmStatus)
        {
            return (false, "Trạng thái giao dịch không cho phép xác nhận.", order);
        }

        var paymentAmount = order.PaymentDetails?.Amount ?? order.TotalAmount;
        if (paymentAmount != order.TotalAmount || order.TotalAmount <= 0)
        {
            return (
                false,
                "Số tiền giao dịch không khớp tổng tiền đơn hàng.",
                order);
        }

        var now = DateTime.UtcNow;
        var statusFilter = Builders<Order>.Filter.In(
            existing => existing.PaymentStatus,
            order.PaymentMethod == PaymentMethods.CashOnDelivery
                ? new[] { PaymentStatuses.Unpaid }
                : new[] { PaymentStatuses.Pending, PaymentStatuses.Expired });
        var filter = Builders<Order>.Filter.And(
            Builders<Order>.Filter.Eq(existing => existing.Id, orderId),
            Builders<Order>.Filter.Eq(
                existing => existing.PaymentMethod,
                order.PaymentMethod),
            order.PaymentMethod == PaymentMethods.CashOnDelivery
                ? Builders<Order>.Filter.Eq(existing => existing.Status, "Đã giao hàng")
                : Builders<Order>.Filter.Eq(
                    "paymentDetails.provider",
                    expectedProvider),
            Builders<Order>.Filter.Ne(existing => existing.Status, "Đã hủy"),
            order.PaymentMethod == PaymentMethods.CashOnDelivery
                ? Builders<Order>.Filter.Empty
                : Builders<Order>.Filter.Eq(
                    "paymentDetails.paidAtUtc",
                    BsonNull.Value),
            statusFilter);
        var update = Builders<Order>.Update
            .Set(existing => existing.PaymentStatus, PaymentStatuses.Paid)
            .Set(existing => existing.UpdatedAt, now)
            .Set("paymentDetails.provider", expectedProvider)
            .Set("paymentDetails.amount", paymentAmount)
            .Set("paymentDetails.currency", "VND")
            .Set("paymentDetails.paidAtUtc", now)
            .Set("paymentDetails.confirmedByUserId", adminUserId)
            .Set("paymentDetails.confirmedByName", adminName)
            .Set("paymentDetails.confirmedAtUtc", now)
            .Set("paymentDetails.bankTransactionReference", transactionReference)
            .Set("paymentDetails.confirmationNote", note)
            .Push(existing => existing.PaymentHistory, new PaymentStatusHistoryEntry
            {
                Status = PaymentStatuses.Paid,
                ChangedAtUtc = now,
                ChangedBy = adminName,
                Note = string.IsNullOrWhiteSpace(note)
                    ? $"Admin xác nhận đã nhận tiền qua {expectedProvider}."
                    : note.Trim()
            });

        var updated = await _orders.FindOneAndUpdateAsync(
            filter,
            update,
            new FindOneAndUpdateOptions<Order>
            {
                ReturnDocument = ReturnDocument.After
            });
        if (updated == null)
        {
            var latest = await _orders
                .Find(existing => existing.Id == orderId)
                .FirstOrDefaultAsync();
            return (
                false,
                "Giao dịch đã thay đổi hoặc được xác nhận ở phiên khác.",
                latest);
        }

        return (true, "Đã xác nhận đã nhận tiền chuyển khoản.", updated);
    }
}
