using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public class CustomerVoucherService
    {
        private readonly IMongoCollection<CustomerVoucher> _vouchers;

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
    }
}
