using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public class CustomerVoucherService
    {
        private readonly IMongoCollection<CustomerVoucher> _vouchers;
        private readonly SemaphoreSlim _indexLock = new(1, 1);
        private volatile bool _indexEnsured;

        public CustomerVoucherService(MongoDbService mongoDb)
        {
            _vouchers = mongoDb.Database
                .GetCollection<CustomerVoucher>("customer_vouchers");
        }

        public async Task<List<CustomerVoucher>> GetByUserIdAsync(string userId)
        {
            if (!ObjectId.TryParse(userId, out _))
            {
                return new List<CustomerVoucher>();
            }

            return await _vouchers.Find(x => x.UserId == userId)
                .SortBy(x => x.ExpiresAt)
                .ToListAsync();
        }

        public async Task<bool> SaveAsync(string userId, Voucher voucher)
        {
            if (!ObjectId.TryParse(userId, out _) ||
                !ObjectId.TryParse(voucher.Id, out _))
            {
                return false;
            }

            await EnsureVoucherIndexAsync();

            try
            {
                var result = await _vouchers.UpdateOneAsync(
                    CreateVoucherFilter(userId, voucher.Id!),
                    CreateVoucherUpsert(userId, voucher),
                    new UpdateOptions { IsUpsert = true });
                return result.UpsertedId != null;
            }
            catch (MongoWriteException ex)
                when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                return false;
            }
        }

        public async Task<bool> SaveAsync(
            IClientSessionHandle session,
            string userId,
            Voucher voucher)
        {
            if (!ObjectId.TryParse(userId, out _) ||
                !ObjectId.TryParse(voucher.Id, out _))
            {
                return false;
            }

            await EnsureVoucherIndexAsync();
            var result = await _vouchers.UpdateOneAsync(
                session,
                CreateVoucherFilter(userId, voucher.Id!),
                CreateVoucherUpsert(userId, voucher),
                new UpdateOptions { IsUpsert = true });
            return result.UpsertedId != null;
        }

        public async Task MarkRedeemedAsync(
            string userId,
            string voucherId,
            DateTime redeemedAt)
        {
            if (!ObjectId.TryParse(userId, out _) ||
                !ObjectId.TryParse(voucherId, out _))
            {
                return;
            }

            await _vouchers.UpdateOneAsync(
                saved => saved.UserId == userId &&
                         saved.VoucherId == voucherId &&
                         saved.RedeemedAt == null,
                Builders<CustomerVoucher>.Update.Set(
                    saved => saved.RedeemedAt,
                    redeemedAt));
        }

        public async Task MarkUnredeemedAsync(
            string userId,
            string voucherId,
            DateTime redeemedAt)
        {
            if (!ObjectId.TryParse(userId, out _) ||
                !ObjectId.TryParse(voucherId, out _))
            {
                return;
            }

            await _vouchers.UpdateOneAsync(
                saved => saved.UserId == userId &&
                         saved.VoucherId == voucherId &&
                         saved.RedeemedAt == redeemedAt,
                Builders<CustomerVoucher>.Update.Set(
                    saved => saved.RedeemedAt,
                    (DateTime?)null));
        }

        public async Task EnsureVoucherIndexAsync()
        {
            if (_indexEnsured)
                return;

            await _indexLock.WaitAsync();
            try
            {
                if (_indexEnsured)
                    return;

                var keys = Builders<CustomerVoucher>.IndexKeys
                    .Ascending(saved => saved.UserId)
                    .Ascending(saved => saved.VoucherId);
                var options = new CreateIndexOptions<CustomerVoucher>
                {
                    Unique = true,
                    PartialFilterExpression = new BsonDocument(
                        "voucherId",
                        new BsonDocument("$exists", true))
                };
                await _vouchers.Indexes.CreateOneAsync(
                    new CreateIndexModel<CustomerVoucher>(keys, options));
                _indexEnsured = true;
            }
            finally
            {
                _indexLock.Release();
            }
        }

        private static FilterDefinition<CustomerVoucher> CreateVoucherFilter(
            string userId,
            string voucherId) =>
            Builders<CustomerVoucher>.Filter.And(
                Builders<CustomerVoucher>.Filter.Eq(
                    saved => saved.UserId,
                    userId),
                Builders<CustomerVoucher>.Filter.Eq(
                    saved => saved.VoucherId,
                    voucherId));

        private static UpdateDefinition<CustomerVoucher> CreateVoucherUpsert(
            string userId,
            Voucher voucher) =>
            Builders<CustomerVoucher>.Update
                .SetOnInsert(saved => saved.UserId, userId)
                .SetOnInsert(saved => saved.VoucherId, voucher.Id)
                .SetOnInsert(saved => saved.Code, voucher.Code)
                .SetOnInsert(saved => saved.Title, voucher.Name)
                .SetOnInsert(saved => saved.Description, voucher.Description)
                .SetOnInsert(saved => saved.DiscountType,
                    voucher.DiscountType == "Percentage" ? "Percent" :
                    voucher.DiscountType == "FixedAmount" ? "Amount" :
                    voucher.DiscountType)
                .SetOnInsert(saved => saved.DiscountValue, voucher.DiscountValue)
                .SetOnInsert(saved => saved.MinimumOrderAmount, voucher.MinimumOrderAmount)
                .SetOnInsert(saved => saved.MaximumDiscountAmount, voucher.MaximumDiscountAmount)
                .SetOnInsert(saved => saved.StartsAt, voucher.StartsAtUtc)
                .SetOnInsert(saved => saved.ExpiresAt, voucher.EndsAtUtc)
                .SetOnInsert(saved => saved.BannerImage, voucher.BannerImage)
                .SetOnInsert(saved => saved.IsActive, voucher.IsActive);
    }
}
