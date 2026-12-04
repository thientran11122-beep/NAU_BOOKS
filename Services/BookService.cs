
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public class BookService
    {
        private const string CollectionName = "books";
        private readonly IMongoCollection<Book> _books;

        public BookService(MongoDbService mongoDbService)
        {
            _books = mongoDbService.Database
                .GetCollection<Book>(CollectionName);
        }

        // 1. Lấy tất cả sách
        public async Task<List<Book>> GetAllAsync()
        {
            return await _books
                .Find(_ => true)
                .SortByDescending(x => x.CreatedAt)
                .ToListAsync();
        }

        public Task<List<Book>> GetActiveAsync() => _books
            .Find(book => book.IsActive)
            .SortByDescending(book => book.CreatedAt)
            .ToListAsync();

        public Task<List<Book>> GetBestSellersAsync(int limit = 8) => _books
            .Find(book => book.IsActive)
            .SortByDescending(book => book.Sold)
            .ThenByDescending(book => book.CreatedAt)
            .Limit(Math.Clamp(limit, 1, 48))
            .ToListAsync();

        public Task<List<Book>> GetNewArrivalsAsync(int limit = 4) => _books
            .Find(book => book.IsActive && book.IsNew)
            .SortByDescending(book => book.CreatedAt)
            .Limit(Math.Clamp(limit, 1, 48))
            .ToListAsync();

        // 2. Lấy sách theo ID
        public async Task<Book?> GetByIdAsync(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return null;

            return await _books
                .Find(x => x.Id == id)
                .FirstOrDefaultAsync();
        }

        // 3. Lấy sách nổi bật
        public async Task<List<Book>> GetFeaturedAsync()
        {
            return await _books
                .Find(x => x.IsFeatured && x.IsActive)
                .SortByDescending(x => x.CreatedAt)
                .ToListAsync();
        }

        public async Task<List<Book>> GetRelatedAsync(
            string categoryId,
            string excludedBookId,
            int limit = 4)
        {
            if (!ObjectId.TryParse(categoryId, out _) ||
                !ObjectId.TryParse(excludedBookId, out _))
            {
                return new List<Book>();
            }

            var filter = Builders<Book>.Filter.And(
                Builders<Book>.Filter.Eq(x => x.Category, categoryId),
                Builders<Book>.Filter.Eq(x => x.IsActive, true),
                Builders<Book>.Filter.Ne(x => x.Id, excludedBookId));

            return await _books
                .Find(filter)
                .SortByDescending(x => x.Sold)
                .ThenByDescending(x => x.CreatedAt)
                .Limit(Math.Clamp(limit, 1, 12))
                .ToListAsync();
        }

        // 4. Tìm kiếm sách
        public async Task<List<Book>> SearchAsync(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return await GetAllAsync();

            var filters = new List<FilterDefinition<Book>>
            {
                Builders<Book>.Filter.Regex(
                    x => x.Title,
                    new BsonRegularExpression(
                        System.Text.RegularExpressions.Regex.Escape(keyword.Trim()),
                        "i"
                    )
                ),
                Builders<Book>.Filter.Regex(
                    x => x.Author,
                    new BsonRegularExpression(
                        System.Text.RegularExpressions.Regex.Escape(keyword.Trim()),
                        "i"
                    )
                )
            };

            if (ObjectId.TryParse(keyword.Trim(), out var categoryId))
                filters.Add(Builders<Book>.Filter.Eq(x => x.Category, categoryId.ToString()));

            var filter = Builders<Book>.Filter.Or(filters);

            return await _books
                .Find(filter)
                .SortByDescending(x => x.CreatedAt)
                .ToListAsync();
        }

        public async Task<List<Book>> SearchActiveAsync(
            string? keyword,
            string? categoryId = null,
            int limit = 30)
        {
            var filters = new List<FilterDefinition<Book>>
            {
                Builders<Book>.Filter.Eq(book => book.IsActive, true),
                Builders<Book>.Filter.Gt(book => book.Stock, 0)
            };

            if (!string.IsNullOrWhiteSpace(categoryId))
            {
                if (!ObjectId.TryParse(categoryId, out var parsedCategoryId))
                    return new List<Book>();

                filters.Add(Builders<Book>.Filter.Eq(
                    book => book.Category,
                    parsedCategoryId.ToString()));
            }

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var escapedKeyword = System.Text.RegularExpressions.Regex.Escape(
                    keyword.Trim());
                var searchFilters = new[]
                {
                    Builders<Book>.Filter.Regex(
                        book => book.Title,
                        new BsonRegularExpression(escapedKeyword, "i")),
                    Builders<Book>.Filter.Regex(
                        book => book.Author,
                        new BsonRegularExpression(escapedKeyword, "i")),
                    Builders<Book>.Filter.Regex(
                        book => book.ISBN,
                        new BsonRegularExpression(escapedKeyword, "i"))
                };
                filters.Add(Builders<Book>.Filter.Or(searchFilters));
            }

            return await _books
                .Find(Builders<Book>.Filter.And(filters))
                .SortBy(book => book.Title)
                .Limit(Math.Clamp(limit, 1, 50))
                .ToListAsync();
        }

        public async Task<List<Book>> GetByIdsAsync(IEnumerable<string> ids)
        {
            var validIds = ids
                .Where(id => ObjectId.TryParse(id, out _))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (validIds.Count == 0)
                return new List<Book>();

            return await _books
                .Find(Builders<Book>.Filter.In(book => book.Id, validIds))
                .ToListAsync();
        }

        // 5. Lấy sách theo danh mục
        public async Task<List<Book>> GetByCategoryAsync(string category)
        {
            if (string.IsNullOrWhiteSpace(category))
                return new List<Book>();

            if (!ObjectId.TryParse(category.Trim(), out var categoryId))
                return new List<Book>();

            var filter = Builders<Book>.Filter.Eq(x => x.Category, categoryId.ToString());

            return await _books
                .Find(filter)
                .ToListAsync();
        }

        // 6. Thêm sách mới
        public async Task CreateAsync(Book book)
        {
            book.Id = null;
            book.CreatedAt = DateTime.UtcNow;

            await _books.InsertOneAsync(book);
        }

        // 7. Cập nhật sách
        public async Task<bool> UpdateAsync(string id, Book book)
        {
            if (!ObjectId.TryParse(id, out _))
                return false;

            book.Id = id;

            var update = Builders<Book>.Update
                .Set(x => x.Title, book.Title)
                .Set(x => x.Author, book.Author)
                .Set(x => x.Category, book.Category)
                .Set(x => x.Publisher, book.Publisher)
                .Set(x => x.ISBN, book.ISBN)
                .Set(x => x.Description, book.Description)
                .Set(x => x.ImageUrl, book.ImageUrl)
                .Set(x => x.Price, book.Price)
                .Set(x => x.OriginalPrice, book.OriginalPrice)
                .Set(x => x.Stock, book.Stock)
                .Set(x => x.IsFeatured, book.IsFeatured);

            var result = await _books.UpdateOneAsync(x => x.Id == id, update);

            return result.MatchedCount > 0;
        }

        // 8. Xóa sách
        public async Task<bool> DeleteAsync(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return false;

            var result = await _books.DeleteOneAsync(
                x => x.Id == id
            );

            return result.DeletedCount > 0;
        }

        // 9. Kiểm tra tồn kho
        public async Task<bool> CheckStockAsync(string id, int quantity)
        {
            if (!ObjectId.TryParse(id, out _) || quantity <= 0)
                return false;

            var book = await GetByIdAsync(id);

            return book != null && book.Stock >= quantity;
        }

        // 10. Đếm tổng số sách
        public async Task<long> CountAsync()
        {
            return await _books.CountDocumentsAsync(
                Builders<Book>.Filter.Empty
            );
        }
    }
}
