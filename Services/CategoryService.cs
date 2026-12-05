using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using MongoDB.Bson;

namespace NAU_BOOKS.Web.Services
{
    public class CategoryService
    {
        private readonly IMongoCollection<Category> _categories;

        public CategoryService(MongoDbService mongoDbService)
        {
            _categories = mongoDbService.Database.GetCollection<Category>("categories");
        }

        public Task<List<Category>> GetAllAsync() => _categories
            .Find(_ => true)
            .SortBy(category => category.Name)
            .ToListAsync();

        public Task<List<Category>> GetActiveAsync() => _categories
            .Find(category => category.IsActive)
            .SortBy(category => category.Name)
            .ToListAsync();

        public Task<List<Category>> GetSuggestionCategoriesAsync(int limit = 8) =>
            _categories
                .Find(category => category.IsActive)
                .SortBy(category => category.Name)
                .Limit(Math.Clamp(limit, 1, 12))
                .ToListAsync();

        public Task<List<Category>> SearchActiveAsync(string keyword, int limit = 100)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return Task.FromResult(new List<Category>());

            var filter = Builders<Category>.Filter.And(
                Builders<Category>.Filter.Eq(category => category.IsActive, true),
                Builders<Category>.Filter.Regex(
                    category => category.Name,
                    new MongoDB.Bson.BsonRegularExpression(
                        VietnameseSearchPattern.Create(keyword),
                        "i")));

            return _categories
                .Find(filter)
                .SortBy(category => category.Name)
                .Limit(Math.Clamp(limit, 1, 100))
                .ToListAsync();
        }

        public async Task<Category?> GetByIdAsync(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return null;

            return await _categories
                .Find(category => category.Id == id)
                .FirstOrDefaultAsync();
        }

        public Task CreateAsync(Category category) =>
            _categories.InsertOneAsync(category);

        public async Task<bool> UpdateAsync(string id, Category category)
        {
            if (!ObjectId.TryParse(id, out _))
                return false;

            var result = await _categories.UpdateOneAsync(
                existing => existing.Id == id,
                Builders<Category>.Update
                    .Set(existing => existing.Name, category.Name)
                    .Set(existing => existing.Slug, category.Slug)
                    .Set(existing => existing.Description, category.Description)
                    .Set(existing => existing.IsActive, category.IsActive));
            return result.MatchedCount > 0;
        }

        public async Task<bool> SetActiveAsync(string id, bool isActive)
        {
            if (!ObjectId.TryParse(id, out _))
                return false;

            var result = await _categories.UpdateOneAsync(
                category => category.Id == id,
                Builders<Category>.Update.Set(category => category.IsActive, isActive));
            return result.MatchedCount > 0;
        }
    }
}
