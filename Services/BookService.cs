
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

        public async Task<(List<Book> Books, long TotalCount, int Page)>
            GetNewArrivalsPageAsync(int page, int pageSize)
        {
            var filter = Builders<Book>.Filter.And(
                Builders<Book>.Filter.Eq(book => book.IsActive, true),
                Builders<Book>.Filter.Eq(book => book.IsNew, true));
            var totalCount = await _books.CountDocumentsAsync(filter);
            if (totalCount == 0)
                return (new List<Book>(), 0, 1);

            var boundedPageSize = Math.Clamp(pageSize, 1, 48);
            var totalPages = (int)Math.Min(
                Math.Ceiling(totalCount / (double)boundedPageSize),
                int.MaxValue);
            var selectedPage = Math.Clamp(page, 1, totalPages);
            var skip = (int)Math.Min(
                (long)(selectedPage - 1) * boundedPageSize,
                int.MaxValue);
            var books = await _books
                .Find(filter)
                .SortByDescending(book => book.CreatedAt)
                .Skip(skip)
                .Limit(boundedPageSize)
                .ToListAsync();

            return (books, totalCount, selectedPage);
        }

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

        public async Task<(List<Book> Books, long TotalCount, int Page)> SearchCatalogAsync(
            string keyword,
            string? categoryId,
            IReadOnlyCollection<string> matchingCategoryIds,
            int page,
            int pageSize)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return (new List<Book>(), 0, 1);

            var validCategoryIds = matchingCategoryIds
                .Where(id => ObjectId.TryParse(id, out _))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var filters = new List<FilterDefinition<Book>>
            {
                Builders<Book>.Filter.Eq(book => book.IsActive, true)
            };

            if (!string.IsNullOrWhiteSpace(categoryId))
            {
                if (!ObjectId.TryParse(categoryId, out _))
                    return (new List<Book>(), 0, 1);

                filters.Add(Builders<Book>.Filter.Eq(book => book.Category, categoryId));
            }

            var regexPattern = VietnameseSearchPattern.Create(keyword);
            var regex = new MongoDB.Bson.BsonRegularExpression(regexPattern, "i");
            var searchFilters = new List<FilterDefinition<Book>>
            {
                Builders<Book>.Filter.Regex(book => book.Title, regex),
                Builders<Book>.Filter.Regex(book => book.Author, regex),
                Builders<Book>.Filter.Regex(book => book.Publisher, regex),
                Builders<Book>.Filter.Regex(book => book.ISBN, regex)
            };
            if (validCategoryIds.Count > 0)
            {
                searchFilters.Add(
                    Builders<Book>.Filter.In(book => book.Category, validCategoryIds));
            }

            filters.Add(Builders<Book>.Filter.Or(searchFilters));
            var filter = Builders<Book>.Filter.And(filters);
            var totalCount = await _books.CountDocumentsAsync(filter);
            if (totalCount == 0)
                return (new List<Book>(), 0, 1);

            var titleMatch = RegexMatch("$title", regexPattern);
            var authorMatch = RegexMatch("$author", regexPattern);
            var categoryMatch = validCategoryIds.Count == 0
                ? new MongoDB.Bson.BsonDocument("$eq", new MongoDB.Bson.BsonArray { 1, 0 })
                : new MongoDB.Bson.BsonDocument(
                    "$in",
                    new MongoDB.Bson.BsonArray
                    {
                        "$category",
                        new MongoDB.Bson.BsonArray(validCategoryIds)
                    });
            var priority = new MongoDB.Bson.BsonDocument(
                "$switch",
                new MongoDB.Bson.BsonDocument
                {
                    {
                        "branches",
                        new MongoDB.Bson.BsonArray
                        {
                            new MongoDB.Bson.BsonDocument
                            {
                                { "case", titleMatch },
                                { "then", 0 }
                            },
                            new MongoDB.Bson.BsonDocument
                            {
                                { "case", authorMatch },
                                { "then", 1 }
                            },
                            new MongoDB.Bson.BsonDocument
                            {
                                { "case", categoryMatch },
                                { "then", 2 }
                            }
                        }
                    },
                    { "default", 3 }
                });
            var boundedPageSize = Math.Clamp(pageSize, 1, 50);
            var totalPages = (int)Math.Ceiling(totalCount / (double)boundedPageSize);
            var selectedPage = Math.Clamp(page, 1, totalPages);
            var skip = (long)(selectedPage - 1) * boundedPageSize;
            var books = await _books.Aggregate()
                .Match(filter)
                .AppendStage<Book>(
                    new MongoDB.Bson.BsonDocument(
                        "$addFields",
                        new MongoDB.Bson.BsonDocument("__searchPriority", priority)))
                .Sort(new MongoDB.Bson.BsonDocument
                {
                    { "__searchPriority", 1 },
                    { "title", 1 }
                })
                .Skip(skip)
                .Limit(boundedPageSize)
                .ToListAsync();

            return (books, totalCount, selectedPage);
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

        private static MongoDB.Bson.BsonDocument RegexMatch(
            string field,
            string pattern) =>
            new(
                "$regexMatch",
                new MongoDB.Bson.BsonDocument
                {
                    {
                        "input",
                        new MongoDB.Bson.BsonDocument(
                            "$ifNull",
                            new MongoDB.Bson.BsonArray { field, string.Empty })
                    },
                    { "regex", pattern },
                    { "options", "i" }
                });
    }
}
