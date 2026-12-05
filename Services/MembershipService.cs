using System.Collections.Concurrent;
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Services;

public sealed class MembershipService
{
    private static readonly string[] TierOrder =
    [
        "bronze",
        "silver",
        "gold",
        "diamond"
    ];

    private readonly IMongoCollection<MembershipConfiguration> _configurations;
    private readonly IMongoCollection<MembershipChangeHistory> _history;
    private readonly IMongoCollection<User> _users;
    private readonly IMongoCollection<Order> _orders;
    private readonly VoucherService _voucherService;
    private readonly CustomerVoucherService _customerVoucherService;
    private readonly NotificationService _notificationService;
    private readonly ILogger<MembershipService> _logger;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _userLocks =
        new(StringComparer.Ordinal);

    public MembershipService(
        MongoDbService mongoDb,
        VoucherService voucherService,
        CustomerVoucherService customerVoucherService,
        NotificationService notificationService,
        ILogger<MembershipService> logger)
    {
        _configurations = mongoDb.Database
            .GetCollection<MembershipConfiguration>("membership_configuration");
        _history = mongoDb.Database
            .GetCollection<MembershipChangeHistory>("membership_histories");
        _users = mongoDb.Database.GetCollection<User>("Users");
        _orders = mongoDb.Database.GetCollection<Order>("orders");
        _voucherService = voucherService;
        _customerVoucherService = customerVoucherService;
        _notificationService = notificationService;
        _logger = logger;
    }

    public async Task<MembershipConfiguration> GetConfigurationAsync(
        CancellationToken cancellationToken = default)
    {
        var stored = await _configurations
            .Find(configuration => configuration.Id == "default")
            .FirstOrDefaultAsync(cancellationToken);

        return stored ?? new MembershipConfiguration();
    }

    public async Task SaveConfigurationAsync(
        MembershipConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        ValidateConfiguration(configuration);
        configuration.Id = "default";

        await _configurations.ReplaceOneAsync(
            item => item.Id == configuration.Id,
            configuration,
            new ReplaceOptions { IsUpsert = true },
            cancellationToken);
    }

    public async Task<MembershipSummaryViewModel> GetSummaryAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(userId, out _))
            throw new ArgumentException("Mã tài khoản không hợp lệ.", nameof(userId));

        await RecalculateUserAsync(
            userId,
            "Cập nhật hồ sơ",
            orderId: null,
            invalidatedOrder: true,
            notifyUpgrade: true,
            cancellationToken);

        var user = await _users
            .Find(account => account.Id == userId)
            .FirstOrDefaultAsync(cancellationToken);
        if (user == null)
            throw new InvalidOperationException("Không tìm thấy tài khoản thành viên.");

        var configuration = await GetConfigurationAsync(cancellationToken);
        var tierIndex = IndexOfTier(configuration, user.MembershipTierKey);
        var tier = configuration.Tiers[tierIndex];
        await EnsureBirthdayVoucherAsync(
            user,
            configuration,
            cancellationToken);
        if (user.MembershipTierInitialized &&
            tier.Key != configuration.Tiers[0].Key)
        {
            await EnsureConfiguredVoucherAsync(
                userId,
                tier,
                cancellationToken);
        }

        var orderCount = user.MembershipCompletedOrderCount;
        var nextTier = tierIndex + 1 < configuration.Tiers.Count
            ? configuration.Tiers[tierIndex + 1]
            : null;
        var progress = nextTier == null
            ? 100
            : Math.Clamp(
                (int)Math.Round(
                    (double)(orderCount - tier.MinimumOrders) /
                    (nextTier.MinimumOrders - tier.MinimumOrders) * 100),
                0,
                100);

        return new MembershipSummaryViewModel
        {
            TierKey = tier.Key,
            TierName = tier.Name,
            BadgeImage = tier.BadgeImage,
            CompletedOrderCount = orderCount,
            AchievedAtUtc = user.MembershipTierAchievedAtUtc,
            OrdersToNextTier = nextTier == null
                ? null
                : Math.Max(0, nextTier.MinimumOrders - orderCount),
            NextTierName = nextTier?.Name,
            ProgressPercent = progress,
            Benefits = (tier.Benefits ?? new List<MembershipBenefit>())
                .Where(benefit => benefit.Enabled &&
                                  !string.IsNullOrWhiteSpace(benefit.Name))
                .ToList(),
            CelebrationPending = user.MembershipCelebrationPending,
            CelebrationTierKey = user.MembershipCelebrationTierKey
        };
    }

    public async Task ClearCelebrationAsync(
        string userId,
        string? tierKey,
        CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(userId, out _) ||
            string.IsNullOrWhiteSpace(tierKey))
        {
            return;
        }

        await _users.UpdateOneAsync(
            account => account.Id == userId &&
                       account.MembershipCelebrationPending &&
                       account.MembershipCelebrationTierKey == tierKey,
            Builders<User>.Update
                .Set(account => account.MembershipCelebrationPending, false)
                .Unset(account => account.MembershipCelebrationTierKey),
            cancellationToken: cancellationToken);
    }

    public async Task RecalculateUserAsync(
        string userId,
        string reason,
        string? orderId,
        bool invalidatedOrder,
        bool notifyUpgrade = true,
        CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(userId, out _))
            return;

        var userLock = _userLocks.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await userLock.WaitAsync(cancellationToken);
        try
        {
            var user = await _users
                .Find(account => account.Id == userId)
                .FirstOrDefaultAsync(cancellationToken);
            if (user == null || user.Role != "Customer")
                return;

            var configuration = await GetConfigurationAsync(cancellationToken);
            ValidateConfiguration(configuration);
            var count = await CountEligibleOrdersAsync(userId, cancellationToken);
            await ApplyMembershipAsync(
                user,
                count,
                configuration,
                reason,
                orderId,
                invalidatedOrder,
                notifyUpgrade,
                cancellationToken);
        }
        finally
        {
            userLock.Release();
        }
    }

    public async Task<int> RecalculateAllCustomersAsync(
        bool invalidatedOrder = true,
        CancellationToken cancellationToken = default)
    {
        var configuration = await GetConfigurationAsync(cancellationToken);
        ValidateConfiguration(configuration);
        var customers = await _users
            .Find(account => account.Role == "Customer")
            .ToListAsync(cancellationToken);
        var orderCounts = await GetEligibleOrderCountsAsync(cancellationToken);
        var updatedCount = 0;

        foreach (var customer in customers)
        {
            if (string.IsNullOrWhiteSpace(customer.Id))
                continue;

            var count = orderCounts.TryGetValue(customer.Id, out var value)
                ? value
                : 0;
            var changed = await ApplyMembershipAsync(
                customer,
                count,
                configuration,
                "Đồng bộ bởi Admin",
                orderId: null,
                invalidatedOrder,
                notifyUpgrade: false,
                cancellationToken);
            if (changed)
                updatedCount++;
        }

        return updatedCount;
    }

    public async Task<Dictionary<string, long>> GetTierCustomerCountsAsync(
        CancellationToken cancellationToken = default)
    {
        var configuration = await GetConfigurationAsync(cancellationToken);
        ValidateConfiguration(configuration);
        var customers = await _users
            .Find(account => account.Role == "Customer")
            .ToListAsync(cancellationToken);
        var orderCounts = await GetEligibleOrderCountsAsync(cancellationToken);
        var counts = TierOrder.ToDictionary(key => key, _ => 0L);

        foreach (var customer in customers)
        {
            if (string.IsNullOrWhiteSpace(customer.Id))
                continue;

            var count = orderCounts.TryGetValue(customer.Id, out var value)
                ? value
                : 0;
            var tier = ResolveTier(configuration, count);
            if (customer.MembershipTierInitialized &&
                !configuration.AllowDowngradeOnInvalidatedOrders)
            {
                var existingIndex = IndexOfTier(configuration, customer.MembershipTierKey);
                var resolvedIndex = IndexOfTier(configuration, tier.Key);
                if (resolvedIndex < existingIndex)
                    tier = configuration.Tiers[existingIndex];
            }

            counts[tier.Key]++;
        }

        return counts;
    }

    public async Task<MembershipCustomersViewModel?> GetCustomersByTierAsync(
        string tierKey,
        CancellationToken cancellationToken = default)
    {
        var configuration = await GetConfigurationAsync(cancellationToken);
        ValidateConfiguration(configuration);
        var tier = configuration.Tiers.FirstOrDefault(
            item => item.Key == tierKey);
        if (tier == null)
            return null;

        var customers = await _users
            .Find(account => account.Role == "Customer")
            .SortBy(account => account.FullName)
            .ToListAsync(cancellationToken);
        var orderCounts = await GetEligibleOrderCountsAsync(cancellationToken);
        var rows = new List<MembershipCustomerRowViewModel>();

        foreach (var customer in customers)
        {
            if (string.IsNullOrWhiteSpace(customer.Id))
                continue;

            var count = orderCounts.TryGetValue(customer.Id, out var value)
                ? value
                : 0;
            var resolved = ResolveTier(configuration, count);
            if (customer.MembershipTierInitialized &&
                !configuration.AllowDowngradeOnInvalidatedOrders)
            {
                var existingIndex = IndexOfTier(configuration, customer.MembershipTierKey);
                if (IndexOfTier(configuration, resolved.Key) < existingIndex)
                    resolved = configuration.Tiers[existingIndex];
            }

            if (resolved.Key != tierKey)
                continue;

            rows.Add(new MembershipCustomerRowViewModel
            {
                CustomerId = customer.Id,
                FullName = customer.FullName,
                Email = customer.Email,
                Phone = customer.Phone,
                CompletedOrderCount = count,
                TierName = resolved.Name,
                BadgeImage = resolved.BadgeImage,
                AchievedAtUtc = customer.MembershipTierAchievedAtUtc
            });
        }

        return new MembershipCustomersViewModel
        {
            TierKey = tier.Key,
            TierName = tier.Name,
            BadgeImage = tier.BadgeImage,
            Customers = rows
        };
    }

    public Task<List<MembershipChangeHistory>> GetRecentHistoryAsync(
        string? userId = null,
        int limit = 200,
        CancellationToken cancellationToken = default)
    {
        var filter = string.IsNullOrWhiteSpace(userId)
            ? Builders<MembershipChangeHistory>.Filter.Empty
            : Builders<MembershipChangeHistory>.Filter.Eq(item => item.UserId, userId);

        return _history.Find(filter)
            .SortByDescending(item => item.ChangedAtUtc)
            .Limit(Math.Clamp(limit, 1, 500))
            .ToListAsync(cancellationToken);
    }

    public async Task<MembershipTier?> GetTierByKeyAsync(
        string? tierKey,
        CancellationToken cancellationToken = default)
    {
        var configuration = await GetConfigurationAsync(cancellationToken);
        ValidateConfiguration(configuration);
        return configuration.Tiers.FirstOrDefault(
                   tier => tier.Key == tierKey) ??
               configuration.Tiers[0];
    }

    private async Task<bool> ApplyMembershipAsync(
        User user,
        int completedOrders,
        MembershipConfiguration configuration,
        string reason,
        string? orderId,
        bool invalidatedOrder,
        bool notifyUpgrade,
        CancellationToken cancellationToken,
        int retryCount = 0)
    {
        var resolvedTier = ResolveTier(configuration, completedOrders);
        var wasInitialized = user.MembershipTierInitialized;
        var previousKey = string.IsNullOrWhiteSpace(user.MembershipTierKey)
            ? "bronze"
            : user.MembershipTierKey;
        var previousIndex = IndexOfTier(configuration, previousKey);
        var newIndex = IndexOfTier(configuration, resolvedTier.Key);

        if (invalidatedOrder &&
            !configuration.AllowDowngradeOnInvalidatedOrders &&
            newIndex < previousIndex)
        {
            resolvedTier = configuration.Tiers[previousIndex];
            newIndex = previousIndex;
        }

        var tierChanged = previousKey != resolvedTier.Key;
        var now = DateTime.UtcNow;
        var achievedAt = !wasInitialized
            ? resolvedTier.Key == configuration.Tiers[0].Key
                ? user.CreatedAt
                : null
            : tierChanged
                ? now
                : user.MembershipTierAchievedAtUtc;

        var setFields = Builders<User>.Update
            .Set(account => account.MembershipTierKey, resolvedTier.Key)
            .Set(account => account.MembershipCompletedOrderCount, completedOrders)
            .Set(account => account.MembershipTierAchievedAtUtc, achievedAt)
            .Set(account => account.MembershipTierInitialized, true);
        var isUpgrade = wasInitialized &&
                        tierChanged &&
                        newIndex > previousIndex &&
                        notifyUpgrade;
        if (isUpgrade)
        {
            setFields = setFields
                .Set(account => account.MembershipCelebrationPending, true)
                .Set(account => account.MembershipCelebrationTierKey, resolvedTier.Key);
        }
        else if (tierChanged)
        {
            setFields = setFields
                .Set(account => account.MembershipCelebrationPending, false)
                .Unset(account => account.MembershipCelebrationTierKey);
        }

        var keyFilter = Builders<User>.Filter.Or(
            Builders<User>.Filter.Eq(account => account.MembershipTierKey, previousKey),
            Builders<User>.Filter.Exists("membershipTierKey", false));
        var filter = Builders<User>.Filter.And(
            Builders<User>.Filter.Eq(account => account.Id, user.Id),
            keyFilter,
            Builders<User>.Filter.Or(
                Builders<User>.Filter.Eq(
                    account => account.MembershipCompletedOrderCount,
                    user.MembershipCompletedOrderCount),
                Builders<User>.Filter.Exists(
                    "membershipCompletedOrderCount",
                    false)),
            Builders<User>.Filter.Eq(
                account => account.MembershipTierInitialized,
                wasInitialized));
        var updateResult = await _users.UpdateOneAsync(
            filter,
            setFields,
            cancellationToken: cancellationToken);

        if (updateResult.ModifiedCount == 0)
        {
            var latest = await _users
                .Find(account => account.Id == user.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (latest == null ||
                (latest.MembershipTierInitialized &&
                 latest.MembershipTierKey == resolvedTier.Key &&
                 latest.MembershipCompletedOrderCount == completedOrders))
            {
                return false;
            }

            if (retryCount >= 3)
            {
                _logger.LogWarning(
                    "Không thể đồng bộ hạng cho tài khoản {UserId} sau nhiều lần trạng thái đơn thay đổi đồng thời.",
                    user.Id);
                return false;
            }

            var latestCount = await CountEligibleOrdersAsync(
                user.Id!,
                cancellationToken);
            return await ApplyMembershipAsync(
                latest,
                latestCount,
                configuration,
                reason,
                orderId,
                invalidatedOrder,
                notifyUpgrade,
                cancellationToken,
                retryCount + 1);
        }

        if (wasInitialized && tierChanged)
        {
            var previousTier = configuration.Tiers[previousIndex];
            var history = new MembershipChangeHistory
            {
                UserId = user.Id!,
                PreviousTierKey = previousTier.Key,
                PreviousTierName = previousTier.Name,
                NewTierKey = resolvedTier.Key,
                NewTierName = resolvedTier.Name,
                CompletedOrderCount = completedOrders,
                Reason = reason,
                OrderId = ObjectId.TryParse(orderId, out _) ? orderId : null,
                ChangedAtUtc = now
            };
            await _history.InsertOneAsync(
                history,
                cancellationToken: cancellationToken);

            if (isUpgrade && notifyUpgrade)
            {
                try
                {
                    await _notificationService.CreateMembershipUpgradeNotificationAsync(
                        user.Id!,
                        resolvedTier,
                        cancellationToken);
                }
                catch (Exception exception)
                {
                    _logger.LogError(
                        exception,
                        "Không thể gửi thông báo nâng hạng cho thành viên {UserId}.",
                        user.Id);
                }
            }
        }

        if (isUpgrade)
        {
            await EnsureConfiguredVoucherAsync(
                user.Id!,
                resolvedTier,
                cancellationToken);
        }

        return tierChanged || !wasInitialized ||
               user.MembershipCompletedOrderCount != completedOrders;
    }

    private async Task EnsureConfiguredVoucherAsync(
        string userId,
        MembershipTier tier,
        CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(tier.VoucherTemplateId, out _))
            return;

        var personalVoucher = await _voucherService.IssueMembershipVoucherAsync(
            tier.VoucherTemplateId!,
            userId,
            $"{userId}:{tier.Key}",
            cancellationToken);
        if (personalVoucher == null)
        {
            _logger.LogWarning(
                "Không thể cấp voucher thành viên {TierKey} cho {UserId}: voucher mẫu không còn hợp lệ.",
                tier.Key,
                userId);
            return;
        }

        var saved = await _customerVoucherService.SaveAsync(
            userId,
            personalVoucher);
        if (!saved)
        {
            var alreadyInWallet = (await _customerVoucherService.GetByUserIdAsync(userId))
                .Any(item => item.VoucherId == personalVoucher.Id);
            if (!alreadyInWallet)
            {
                _logger.LogError(
                    "Voucher thành viên {VoucherId} của {UserId} chưa được lưu vào ví.",
                    personalVoucher.Id,
                    userId);
            }
        }
    }

    private async Task EnsureBirthdayVoucherAsync(
        User user,
        MembershipConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (user.DateOfBirth == null ||
            user.DateOfBirth.Value.Date != DateTime.UtcNow.AddHours(7).Date ||
            !ObjectId.TryParse(configuration.BirthdayVoucherTemplateId, out _) ||
            string.IsNullOrWhiteSpace(user.Id))
        {
            return;
        }

        var vietnamNow = DateTime.UtcNow.AddHours(7);
        var year = vietnamNow.Year;
        var voucher = await _voucherService.IssueMembershipVoucherAsync(
            configuration.BirthdayVoucherTemplateId!,
            user.Id,
            $"{user.Id}:birthday:{year}",
            cancellationToken);
        if (voucher == null)
        {
            _logger.LogWarning(
                    "Không thể cấp voucher sinh nhật cho thành viên {UserId}: voucher mẫu không còn hợp lệ.",
                    user.Id);
            return;
        }

        var saved = await _customerVoucherService.SaveAsync(user.Id, voucher);
        if (!saved)
        {
            var alreadyInWallet = (await _customerVoucherService.GetByUserIdAsync(user.Id))
                    .Any(item => item.VoucherId == voucher.Id);
            if (!alreadyInWallet)
            {
                    _logger.LogError(
                        "Voucher sinh nhật {VoucherId} của {UserId} chưa được lưu vào ví.",
                        voucher.Id,
                        user.Id);
            }

            return;
        }

        try
        {
            await _notificationService.CreateBirthdayVoucherNotificationAsync(
                    user.Id,
                    voucher.Code,
                    cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                    exception,
                    "Không thể gửi thông báo voucher sinh nhật cho thành viên {UserId}.",
                    user.Id);
        }
    }

    private async Task<int> CountEligibleOrdersAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var ownerFilter = Builders<Order>.Filter.Or(
            Builders<Order>.Filter.Eq(order => order.UserId, userId),
            Builders<Order>.Filter.Eq(order => order.LegacyUserId, userId));
        var validPayment = Builders<Order>.Filter.Or(
            Builders<Order>.Filter.Eq(
                order => order.PaymentMethod,
                PaymentMethods.CashOnDelivery),
            Builders<Order>.Filter.Exists("paymentMethod", false),
            Builders<Order>.Filter.Eq(
                order => order.PaymentStatus,
                PaymentStatuses.Paid));
        var filter = Builders<Order>.Filter.And(
            ownerFilter,
            Builders<Order>.Filter.Eq(order => order.Status, "Đã giao hàng"),
            Builders<Order>.Filter.Ne(
                order => order.PaymentStatus,
                PaymentStatuses.Refunded),
            validPayment);

        var count = await _orders.CountDocumentsAsync(
            filter,
            cancellationToken: cancellationToken);
        return count > int.MaxValue ? int.MaxValue : (int)count;
    }

    private async Task<Dictionary<string, int>> GetEligibleOrderCountsAsync(
        CancellationToken cancellationToken)
    {
        var eligible = new BsonDocument
        {
            { "status", "Đã giao hàng" },
            { "paymentStatus", new BsonDocument("$ne", PaymentStatuses.Refunded) },
            {
                "$or",
                new BsonArray
                {
                    new BsonDocument("paymentMethod", PaymentMethods.CashOnDelivery),
                    new BsonDocument("paymentMethod", new BsonDocument("$exists", false)),
                    new BsonDocument("paymentStatus", PaymentStatuses.Paid)
                }
            }
        };
        var pipeline = new[]
        {
            new BsonDocument("$match", eligible),
            new BsonDocument("$project", new BsonDocument(
                "ownerId",
                new BsonDocument("$ifNull", new BsonArray { "$userId", "$user" }))),
            new BsonDocument("$match", new BsonDocument(
                "ownerId",
                new BsonDocument("$ne", BsonNull.Value))),
            new BsonDocument("$group", new BsonDocument
            {
                { "_id", "$ownerId" },
                { "count", new BsonDocument("$sum", 1) }
            })
        };
        var results = await _orders
            .Aggregate<BsonDocument>(pipeline)
            .ToListAsync(cancellationToken);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var result in results)
        {
            var id = result["_id"].IsObjectId
                ? result["_id"].AsObjectId.ToString()
                : result["_id"].ToString();
            if (!string.IsNullOrWhiteSpace(id))
                counts[id] = result["count"].ToInt32();
        }

        return counts;
    }

    private static MembershipTier ResolveTier(
        MembershipConfiguration configuration,
        int completedOrders) =>
        configuration.Tiers
            .OrderByDescending(tier => tier.MinimumOrders)
            .First(tier => completedOrders >= tier.MinimumOrders);

    private static int IndexOfTier(
        MembershipConfiguration configuration,
        string key)
    {
        var index = configuration.Tiers.FindIndex(tier => tier.Key == key);
        return index < 0 ? 0 : index;
    }

    public static void ValidateConfiguration(
        MembershipConfiguration configuration)
    {
        if (configuration.Tiers == null ||
            configuration.Tiers.Count != TierOrder.Length)
        {
            throw new ArgumentException("Cấu hình cần có đủ bốn hạng thành viên.");
        }

        for (var index = 0; index < TierOrder.Length; index++)
        {
            var tier = configuration.Tiers[index];
            if (tier.Key != TierOrder[index] ||
                string.IsNullOrWhiteSpace(tier.Name) ||
                tier.MinimumOrders < 0 ||
                tier.MaximumOrders < tier.MinimumOrders ||
                string.IsNullOrWhiteSpace(tier.BadgeImage))
            {
                throw new ArgumentException("Thông tin hoặc thứ tự hạng thành viên không hợp lệ.");
            }

            if (index == 0 && tier.MinimumOrders != 0)
                throw new ArgumentException("Hạng Đồng phải bắt đầu từ 0 đơn.");

            if (index < TierOrder.Length - 1)
            {
                var nextTier = configuration.Tiers[index + 1];
                if (!tier.MaximumOrders.HasValue ||
                    nextTier.MinimumOrders != tier.MaximumOrders.Value + 1)
                {
                    throw new ArgumentException(
                        "Ngưỡng hạng phải liên tục, không chồng lấn và không có khoảng trống.");
                }
            }
            else if (tier.MaximumOrders.HasValue)
            {
                throw new ArgumentException("Hạng Kim Cương không có số đơn tối đa.");
            }
        }
    }
}
