using System.Text.RegularExpressions;
using System.Security.Cryptography;
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Services;

public sealed class VoucherService
{
    private static readonly Regex CodePattern = new(
        "^[A-Z0-9][A-Z0-9_-]{2,49}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly IMongoCollection<Voucher> _vouchers;
    private readonly IMongoCollection<Order> _orders;
    private readonly SemaphoreSlim _indexLock = new(1, 1);
    private volatile bool _indexesEnsured;

    public VoucherService(MongoDbService mongoDbService)
    {
        _vouchers = mongoDbService.Database.GetCollection<Voucher>("vouchers");
        _orders = mongoDbService.Database.GetCollection<Order>("orders");
    }

    public static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Trim().ToUpperInvariant();

    public static bool IsValidCode(string? code) =>
        CodePattern.IsMatch(NormalizeCode(code));

    public async Task EnsureIndexesAsync()
    {
        if (_indexesEnsured)
            return;

        await _indexLock.WaitAsync();
        try
        {
            if (_indexesEnsured)
                return;

            var keys = Builders<Voucher>.IndexKeys
                .Ascending(voucher => voucher.NormalizedCode);
            var options = new CreateIndexOptions<Voucher>
            {
                Unique = true,
                PartialFilterExpression = new BsonDocument(
                    "normalizedCode",
                    new BsonDocument("$type", "string"))
            };
            await _vouchers.Indexes.CreateOneAsync(
                new CreateIndexModel<Voucher>(keys, options));
            await _vouchers.Indexes.CreateOneAsync(
                new CreateIndexModel<Voucher>(
                    Builders<Voucher>.IndexKeys.Ascending(
                        voucher => voucher.MembershipGrantKey),
                    new CreateIndexOptions<Voucher>
                    {
                        Unique = true,
                        PartialFilterExpression = new BsonDocument(
                            "membershipGrantKey",
                            new BsonDocument("$type", "string"))
                    }));
            _indexesEnsured = true;
        }
        finally
        {
            _indexLock.Release();
        }
    }

    public Task<List<Voucher>> GetAllAsync() => _vouchers
        .Find(_ => true)
        .SortBy(voucher => voucher.DisplayOrder)
        .ThenByDescending(voucher => voucher.CreatedAt)
        .ToListAsync();

    public async Task<List<Voucher>> GetCatalogAsync(string? userId)
    {
        var visibleToUser = Builders<Voucher>.Filter.Eq(
            voucher => voucher.IsPublic,
            true);

        if (ObjectId.TryParse(userId, out _))
        {
            visibleToUser = Builders<Voucher>.Filter.Or(
                visibleToUser,
                Builders<Voucher>.Filter.AnyEq(
                    voucher => voucher.ApplicableUserIds,
                    userId));
        }

        var hasRemainingUses = new BsonDocumentFilterDefinition<Voucher>(
            new BsonDocument("$or", new BsonArray
            {
                new BsonDocument("usageLimit", BsonNull.Value),
                new BsonDocument("$expr", new BsonDocument("$lt",
                    new BsonArray { "$usedCount", "$usageLimit" }))
            }));

        return await _vouchers
            .Find(Builders<Voucher>.Filter.And(
                Builders<Voucher>.Filter.Eq(voucher => voucher.IsActive, true),
                visibleToUser,
                hasRemainingUses))
            .SortBy(voucher => voucher.DisplayOrder)
            .ThenBy(voucher => voucher.StartsAtUtc)
            .ToListAsync();
    }

    public async Task<Voucher?> GetByIdAsync(string id)
    {
        if (!ObjectId.TryParse(id, out _))
            return null;

        return await _vouchers
            .Find(voucher => voucher.Id == id)
            .FirstOrDefaultAsync();
    }

    public Task<List<Voucher>> GetByIdsAsync(IEnumerable<string> ids)
    {
        var validIds = ids
            .Where(id => ObjectId.TryParse(id, out _))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (validIds.Count == 0)
            return Task.FromResult(new List<Voucher>());

        return _vouchers.Find(
                Builders<Voucher>.Filter.In(voucher => voucher.Id, validIds))
            .ToListAsync();
    }

    public async Task<Voucher?> GetByCodeAsync(string? code)
    {
        var normalizedCode = NormalizeCode(code);
        if (!IsValidCode(normalizedCode))
            return null;

        return await _vouchers
            .Find(voucher => voucher.NormalizedCode == normalizedCode)
            .FirstOrDefaultAsync();
    }

    public async Task CreateAsync(Voucher voucher)
    {
        await EnsureIndexesAsync();
        voucher.Id = null;
        voucher.Code = NormalizeCode(voucher.Code);
        voucher.NormalizedCode = voucher.Code;
        voucher.UsedCount = 0;
        voucher.Redemptions = new List<VoucherRedemption>();
        voucher.CreatedAt = DateTime.UtcNow;
        voucher.UpdatedAt = voucher.CreatedAt;
        await _vouchers.InsertOneAsync(voucher);
    }

    public async Task<Voucher?> IssueMembershipVoucherAsync(
        string templateId,
        string userId,
        string grantKey,
        CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(templateId, out _) ||
            !ObjectId.TryParse(userId, out _) ||
            string.IsNullOrWhiteSpace(grantKey))
        {
            return null;
        }

        await EnsureIndexesAsync();
        var existingGrant = await _vouchers
            .Find(voucher => voucher.MembershipGrantKey == grantKey)
            .FirstOrDefaultAsync(cancellationToken);
        if (existingGrant != null)
            return existingGrant;

        var template = await GetByIdAsync(templateId);
        var now = DateTime.UtcNow;
        if (template == null ||
            !template.IsActive ||
            template.EndsAtUtc <= now ||
            template.EndsAtUtc <= template.StartsAtUtc ||
            template.UsageLimit is int usageLimit &&
            template.UsedCount >= usageLimit ||
            template.PerUserLimit < 1 ||
            !IsValidDiscount(template))
        {
            return null;
        }

        var code = $"MB{Convert.ToHexString(RandomNumberGenerator.GetBytes(10))}";
        var voucher = new Voucher
        {
            Code = code,
            NormalizedCode = code,
            Name = template.Name,
            Description = template.Description,
            DiscountType = template.DiscountType,
            DiscountValue = template.DiscountValue,
            MinimumOrderAmount = template.MinimumOrderAmount,
            MaximumDiscountAmount = template.MaximumDiscountAmount,
            StartsAtUtc = template.StartsAtUtc,
            EndsAtUtc = template.EndsAtUtc,
            UsageLimit = 1,
            UsedCount = 0,
            PerUserLimit = 1,
            IsActive = true,
            IsPublic = false,
            DisplayGroup = "CustomerExclusive",
            ApplicableCategories = template.ApplicableCategories.ToList(),
            ApplicableBookIds = template.ApplicableBookIds.ToList(),
            ExcludedBookIds = template.ExcludedBookIds.ToList(),
            ApplicableUserIds = new List<string> { userId },
            BannerImage = template.BannerImage,
            MembershipGrantKey = grantKey,
            CreatedAt = now,
            UpdatedAt = now
        };

        try
        {
            await _vouchers.InsertOneAsync(
                voucher,
                cancellationToken: cancellationToken);
            return voucher;
        }
        catch (MongoWriteException exception)
            when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            var concurrentlyIssued = await _vouchers
                .Find(item => item.MembershipGrantKey == grantKey)
                .FirstOrDefaultAsync(cancellationToken);
            if (concurrentlyIssued != null)
                return concurrentlyIssued;

            throw;
        }
    }

    public async Task<bool> UpdateAsync(
        string id,
        Voucher updatedVoucher,
        long expectedUpdatedAtTicks)
    {
        if (!ObjectId.TryParse(id, out _))
            return false;

        var existing = await GetByIdAsync(id);
        if (existing == null ||
            existing.UpdatedAt.Ticks != expectedUpdatedAtTicks)
        {
            return false;
        }

        updatedVoucher.Code = NormalizeCode(updatedVoucher.Code);
        updatedVoucher.NormalizedCode = updatedVoucher.Code;
        updatedVoucher.UpdatedAt = DateTime.UtcNow;

        var update = Builders<Voucher>.Update
            .Set(voucher => voucher.Code, updatedVoucher.Code)
            .Set(voucher => voucher.NormalizedCode, updatedVoucher.NormalizedCode)
            .Set(voucher => voucher.Name, updatedVoucher.Name)
            .Set(voucher => voucher.Description, updatedVoucher.Description)
            .Set(voucher => voucher.DiscountType, updatedVoucher.DiscountType)
            .Set(voucher => voucher.DiscountValue, updatedVoucher.DiscountValue)
            .Set(voucher => voucher.MinimumOrderAmount, updatedVoucher.MinimumOrderAmount)
            .Set(voucher => voucher.MaximumDiscountAmount, updatedVoucher.MaximumDiscountAmount)
            .Set(voucher => voucher.StartsAtUtc, updatedVoucher.StartsAtUtc)
            .Set(voucher => voucher.EndsAtUtc, updatedVoucher.EndsAtUtc)
            .Set(voucher => voucher.UsageLimit, updatedVoucher.UsageLimit)
            .Set(voucher => voucher.PerUserLimit, updatedVoucher.PerUserLimit)
            .Set(voucher => voucher.IsActive, updatedVoucher.IsActive)
            .Set(voucher => voucher.IsPublic, updatedVoucher.IsPublic)
            .Set(voucher => voucher.DisplayGroup, updatedVoucher.DisplayGroup)
            .Set(voucher => voucher.ApplicableCategories, updatedVoucher.ApplicableCategories)
            .Set(voucher => voucher.ApplicableBookIds, updatedVoucher.ApplicableBookIds)
            .Set(voucher => voucher.ExcludedBookIds, updatedVoucher.ExcludedBookIds)
            .Set(voucher => voucher.ApplicableUserIds, updatedVoucher.ApplicableUserIds)
            .Set(voucher => voucher.BannerImage, updatedVoucher.BannerImage)
            .Set(voucher => voucher.DisplayOrder, updatedVoucher.DisplayOrder)
            .Set(voucher => voucher.UpdatedAt, updatedVoucher.UpdatedAt);

        var result = await _vouchers.UpdateOneAsync(
            voucher => voucher.Id == id &&
                       voucher.UpdatedAt == existing.UpdatedAt,
            update);

        return result.MatchedCount > 0;
    }

    public async Task<bool> ToggleActiveAsync(string id)
    {
        var existing = await GetByIdAsync(id);
        if (existing == null)
            return false;

        var result = await _vouchers.UpdateOneAsync(
            voucher => voucher.Id == id &&
                       voucher.IsActive == existing.IsActive &&
                       voucher.UpdatedAt == existing.UpdatedAt,
            Builders<Voucher>.Update
                .Set(voucher => voucher.IsActive, !existing.IsActive)
                .Set(voucher => voucher.UpdatedAt, DateTime.UtcNow));

        return result.ModifiedCount > 0;
    }

    public async Task<(bool Success, bool Disabled)> DeleteAsync(string id)
    {
        var existing = await GetByIdAsync(id);
        if (existing == null)
            return (false, false);

        if (existing.UsedCount > 0 ||
            (existing.Redemptions?.Count ?? 0) > 0)
        {
            var disabled = await _vouchers.UpdateOneAsync(
                voucher => voucher.Id == id &&
                           voucher.UpdatedAt == existing.UpdatedAt,
                Builders<Voucher>.Update
                    .Set(voucher => voucher.IsActive, false)
                    .Set(voucher => voucher.UpdatedAt, DateTime.UtcNow));
            return (disabled.ModifiedCount > 0, true);
        }

        var noRedemptions = new BsonDocumentFilterDefinition<Voucher>(
            new BsonDocument("$expr", new BsonDocument("$eq", new BsonArray
            {
                new BsonDocument("$size", new BsonDocument("$ifNull", new BsonArray
                {
                    "$redemptions",
                    new BsonArray()
                })),
                0
            })));
        var deleted = await _vouchers.DeleteOneAsync(
            Builders<Voucher>.Filter.And(
                Builders<Voucher>.Filter.Eq(voucher => voucher.Id, id),
                Builders<Voucher>.Filter.Eq(voucher => voucher.UpdatedAt, existing.UpdatedAt),
                Builders<Voucher>.Filter.Eq(voucher => voucher.UsedCount, 0),
                noRedemptions));
        return (deleted.DeletedCount > 0, false);
    }

    public async Task<VoucherApplicationResult> ValidateAsync(
        string? code,
        string userId,
        IReadOnlyCollection<VoucherLineItem> items,
        DateTime? now = null)
    {
        if (!ObjectId.TryParse(userId, out _))
            return VoucherApplicationResult.Failure("Vui lòng đăng nhập để sử dụng mã giảm giá.");

        if (!IsValidCode(code))
            return VoucherApplicationResult.Failure("Mã giảm giá không đúng định dạng.");

        var voucher = await GetByCodeAsync(code);
        if (voucher == null)
            return VoucherApplicationResult.Failure("Không tìm thấy mã giảm giá.");

        if (!voucher.IsActive)
            return VoucherApplicationResult.Failure("Mã giảm giá đã bị vô hiệu hóa.");

        if (!CanAccess(voucher, userId))
            return VoucherApplicationResult.Failure("Mã giảm giá này không dành cho tài khoản của bạn.");

        var utcNow = DateTime.SpecifyKind(now ?? DateTime.UtcNow, DateTimeKind.Utc);
        if (voucher.StartsAtUtc > utcNow)
            return VoucherApplicationResult.Failure("Mã giảm giá chưa đến thời gian sử dụng.");

        if (voucher.EndsAtUtc <= utcNow)
            return VoucherApplicationResult.Failure("Mã giảm giá đã hết hạn.");

        if (voucher.UsageLimit is int usageLimit &&
            voucher.UsedCount >= usageLimit)
        {
            return VoucherApplicationResult.Failure("Mã giảm giá đã hết lượt sử dụng.");
        }

        if (voucher.PerUserLimit < 1)
            return VoucherApplicationResult.Failure("Giới hạn sử dụng của mã không hợp lệ.");

        var userUseCount = (voucher.Redemptions ?? new List<VoucherRedemption>()).Count(
            redemption => redemption.UserId == userId);
        if (userUseCount >= voucher.PerUserLimit)
            return VoucherApplicationResult.Failure("Bạn đã sử dụng hết lượt của mã này.");

        if (!IsValidDiscount(voucher))
            return VoucherApplicationResult.Failure("Cấu hình giảm giá của mã không hợp lệ.");

        var subtotal = items
            .Where(item => item.Quantity > 0 && item.UnitPrice > 0)
            .Sum(item => item.UnitPrice * item.Quantity);
        if (subtotal < voucher.MinimumOrderAmount)
        {
            return VoucherApplicationResult.Failure(
                $"Đơn hàng cần đạt tối thiểu {voucher.MinimumOrderAmount:N0} đ để dùng mã.");
        }

        var eligibleSubtotal = CalculateEligibleSubtotal(voucher, items);
        if (eligibleSubtotal <= 0)
            return VoucherApplicationResult.Failure("Không có sản phẩm phù hợp với điều kiện của mã.");

        var discount = voucher.DiscountType switch
        {
            "Percentage" or "Percent" =>
                eligibleSubtotal * voucher.DiscountValue / 100m,
            "FixedAmount" or "Amount" =>
                voucher.DiscountValue,
            _ => 0m
        };

        if (voucher.DiscountType is "Percentage" or "Percent" &&
            voucher.MaximumDiscountAmount is > 0)
        {
            discount = Math.Min(discount, voucher.MaximumDiscountAmount.Value);
        }

        discount = Math.Round(
            Math.Min(discount, eligibleSubtotal),
            0,
            MidpointRounding.AwayFromZero);

        return new VoucherApplicationResult(
            true,
            "Áp dụng mã giảm giá thành công.",
            voucher,
            eligibleSubtotal,
            discount);
    }

    public async Task<bool> TryReserveRedemptionAsync(
        Voucher voucher,
        string userId,
        string orderId,
        decimal discountAmount)
    {
        if (!ObjectId.TryParse(voucher.Id, out var voucherObjectId) ||
            !ObjectId.TryParse(userId, out var userObjectId) ||
            !ObjectId.TryParse(orderId, out _))
        {
            return false;
        }

        var now = DateTime.UtcNow;
        var filters = new List<FilterDefinition<Voucher>>
        {
            Builders<Voucher>.Filter.Eq(
                current => current.Id,
                voucherObjectId.ToString()),
            Builders<Voucher>.Filter.Eq(
                current => current.NormalizedCode,
                voucher.NormalizedCode),
            Builders<Voucher>.Filter.Eq(current => current.IsActive, true),
            Builders<Voucher>.Filter.Lte(current => current.StartsAtUtc, now),
            Builders<Voucher>.Filter.Gt(current => current.EndsAtUtc, now),
            Builders<Voucher>.Filter.Eq(current => current.UpdatedAt, voucher.UpdatedAt)
        };

        if (voucher.UsageLimit is int usageLimit)
        {
            filters.Add(Builders<Voucher>.Filter.Lt(
                current => current.UsedCount,
                usageLimit));
        }

        var redemptionCount = new BsonDocument("$size",
            new BsonDocument("$filter", new BsonDocument
            {
                {
                    "input",
                    new BsonDocument("$ifNull", new BsonArray
                    {
                        "$redemptions",
                        new BsonArray()
                    })
                },
                { "as", "redemption" },
                {
                    "cond",
                    new BsonDocument("$eq", new BsonArray
                    {
                        "$$redemption.userId",
                        new BsonObjectId(userObjectId)
                    })
                }
            }));
        filters.Add(new BsonDocumentFilterDefinition<Voucher>(
            new BsonDocument("$expr", new BsonDocument("$lt",
                new BsonArray { redemptionCount, voucher.PerUserLimit }))));

        var update = Builders<Voucher>.Update
            .Inc(current => current.UsedCount, 1)
            .Push(current => current.Redemptions, new VoucherRedemption
            {
                UserId = userId,
                OrderId = orderId,
                DiscountAmount = discountAmount,
                RedeemedAt = now
            });

        var reserved = await _vouchers.FindOneAndUpdateAsync(
            Builders<Voucher>.Filter.And(filters),
            update,
            new FindOneAndUpdateOptions<Voucher>
            {
                ReturnDocument = ReturnDocument.After
            });

        return reserved != null;
    }

    public async Task<bool> ReleaseRedemptionAsync(
        string voucherId,
        string orderId)
    {
        if (!ObjectId.TryParse(voucherId, out _) ||
            !ObjectId.TryParse(orderId, out _))
        {
            return false;
        }

        var filter = Builders<Voucher>.Filter.And(
            Builders<Voucher>.Filter.Eq(voucher => voucher.Id, voucherId),
            Builders<Voucher>.Filter.ElemMatch(
                voucher => voucher.Redemptions,
                redemption => redemption.OrderId == orderId));
        var update = Builders<Voucher>.Update
            .Inc(voucher => voucher.UsedCount, -1)
            .PullFilter(
                voucher => voucher.Redemptions,
                redemption => redemption.OrderId == orderId);

        var result = await _vouchers.UpdateOneAsync(filter, update);
        if (result.MatchedCount > 0)
            return true;

        var existing = await GetByIdAsync(voucherId);
        return existing != null &&
               !(existing.Redemptions ?? new List<VoucherRedemption>())
               .Any(redemption => redemption.OrderId == orderId);
    }

    public Task<List<Order>> GetOrdersUsingVoucherAsync(string voucherId)
    {
        if (!ObjectId.TryParse(voucherId, out _))
            return Task.FromResult(new List<Order>());

        return _orders
            .Find(order => order.VoucherId == voucherId)
            .SortByDescending(order => order.CreatedAt)
            .ToListAsync();
    }

    public async Task<Dictionary<string, decimal>> GetDiscountTotalsAsync()
    {
        var pipeline = new[]
        {
            new BsonDocument("$match", new BsonDocument
            {
                { "voucherId", new BsonDocument("$exists", true) },
                { "voucherDiscountAmount", new BsonDocument("$gt", 0) },
                { "status", new BsonDocument("$ne", "Đã hủy") }
            }),
            new BsonDocument("$group", new BsonDocument
            {
                { "_id", "$voucherId" },
                { "totalDiscount", new BsonDocument("$sum", "$voucherDiscountAmount") }
            })
        };
        var results = await _orders.Aggregate<BsonDocument>(pipeline).ToListAsync();
        var totals = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var result in results)
        {
            var idValue = result["_id"];
            var id = idValue.IsObjectId
                ? idValue.AsObjectId.ToString()
                : idValue.ToString();
            if (!string.IsNullOrWhiteSpace(id))
                totals[id] = result["totalDiscount"].ToDecimal();
        }

        return totals;
    }

    public static bool CanAccess(Voucher voucher, string? userId) =>
        voucher.IsPublic ||
        (ObjectId.TryParse(userId, out _) &&
         voucher.ApplicableUserIds.Contains(userId!, StringComparer.Ordinal));

    private static bool IsValidDiscount(Voucher voucher)
    {
        if (voucher.DiscountValue <= 0 ||
            voucher.MinimumOrderAmount < 0 ||
            (voucher.MaximumDiscountAmount.HasValue &&
             voucher.MaximumDiscountAmount.Value < 0))
        {
            return false;
        }

        return voucher.DiscountType switch
        {
            "Percentage" or "Percent" => voucher.DiscountValue <= 100,
            "FixedAmount" or "Amount" => true,
            _ => false
        };
    }

    private static decimal CalculateEligibleSubtotal(
        Voucher voucher,
        IReadOnlyCollection<VoucherLineItem> items)
    {
        var bookIds = voucher.ApplicableBookIds.ToHashSet(StringComparer.Ordinal);
        var categoryIds = voucher.ApplicableCategories.ToHashSet(StringComparer.Ordinal);
        var excludedBookIds = voucher.ExcludedBookIds.ToHashSet(StringComparer.Ordinal);
        var hasIncludes = bookIds.Count > 0 || categoryIds.Count > 0;

        return items
            .Where(item =>
                item.Quantity > 0 &&
                item.UnitPrice > 0 &&
                !excludedBookIds.Contains(item.BookId) &&
                (!hasIncludes ||
                 bookIds.Contains(item.BookId) ||
                 categoryIds.Contains(item.CategoryId)))
            .Sum(item => item.UnitPrice * item.Quantity);
    }
}
