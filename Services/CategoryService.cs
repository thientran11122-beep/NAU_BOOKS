using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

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

        public async Task<Category?> GetByIdAsync(string id)
        {
            if (!MongoDB.Bson.ObjectId.TryParse(id, out _))
                return null;

            return await _categories
                .Find(category => category.Id == id)
                .FirstOrDefaultAsync();
        }
    }
}
