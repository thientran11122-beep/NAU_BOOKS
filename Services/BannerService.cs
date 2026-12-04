
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public class BannerService
    {
        private readonly IMongoCollection<Banner> _banners;

        public BannerService(MongoDbService mongoDb)
        {
            _banners = mongoDb.Database
                .GetCollection<Banner>("banners");
        }

        // Lấy toàn bộ banner
        public async Task<List<Banner>> GetAllAsync()
        {
            return await _banners
                .Find(Builders<Banner>.Filter.Empty)
                .SortBy(x => x.SortOrder)
                .ThenByDescending(x => x.CreatedAt)
                .ToListAsync();
        }

        // Lấy banner đang hoạt động và trong thời gian hiển thị
        public async Task<List<Banner>> GetActiveAsync(
            string position = "hero")
        {
            var now = DateTime.UtcNow;
            var positions = position.ToLowerInvariant() switch
            {
                "hero" => new[] { "hero", "Home", "Top" },
                "promo" => new[] { "promo", "Promo" },
                "middle" => new[] { "middle", "Middle", "Bottom" },
                "footer" => new[] { "footer" },
                _ => new[] { position }
            };

            var filter = Builders<Banner>.Filter.And(
                Builders<Banner>.Filter.Eq(x => x.IsActive, true),
                Builders<Banner>.Filter.In(x => x.Position, positions),
                Builders<Banner>.Filter.Or(
                    Builders<Banner>.Filter.Eq(x => x.StartDate, null),
                    Builders<Banner>.Filter.Lte(x => x.StartDate, now)
                ),
                Builders<Banner>.Filter.Or(
                    Builders<Banner>.Filter.Eq(x => x.EndDate, null),
                    Builders<Banner>.Filter.Gte(x => x.EndDate, now)
                )
            );

            var banners = await _banners
                .Find(filter)
                .SortBy(x => x.SortOrder)
                .ToListAsync();

            return banners
                .Where(x => !string.IsNullOrWhiteSpace(x.ImageUrl))
                .ToList();
        }

        // Lấy banner theo ID
        public async Task<Banner?> GetByIdAsync(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return null;

            return await _banners
                .Find(x => x.Id == id)
                .FirstOrDefaultAsync();
        }

        // Thêm banner
        public async Task CreateAsync(Banner banner)
        {
            banner.Id ??= ObjectId.GenerateNewId().ToString();
            banner.CreatedAt = DateTime.UtcNow;
            banner.UpdatedAt = DateTime.UtcNow;

            await _banners.InsertOneAsync(banner);
        }

        // Cập nhật banner
        public async Task<bool> UpdateAsync(Banner banner)
        {
            if (!ObjectId.TryParse(banner.Id, out _))
                return false;

            banner.UpdatedAt = DateTime.UtcNow;

            var result = await _banners.ReplaceOneAsync(
                x => x.Id == banner.Id,
                banner
            );

            return result.ModifiedCount > 0 ||
                   result.MatchedCount > 0;
        }

        // Xóa banner
        public async Task<bool> DeleteAsync(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return false;

            var result = await _banners.DeleteOneAsync(
                x => x.Id == id
            );

            return result.DeletedCount > 0;
        }

        // Bật hoặc tắt banner
        public async Task<bool> ToggleStatusAsync(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return false;

            var banner = await GetByIdAsync(id);

            if (banner == null)
                return false;

            var update = Builders<Banner>.Update
                .Set(x => x.IsActive, !banner.IsActive)
                .Set(x => x.UpdatedAt, DateTime.UtcNow);

            var result = await _banners.UpdateOneAsync(
                x => x.Id == id,
                update
            );

            return result.ModifiedCount > 0;
        }
    }
}
