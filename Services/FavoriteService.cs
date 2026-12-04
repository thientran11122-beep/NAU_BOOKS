using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public class FavoriteService
    {
        private readonly IMongoCollection<FavoriteBook> _favorites;
        private readonly BookService _bookService;
        private readonly SemaphoreSlim _indexLock = new(1, 1);
        private volatile bool _uniqueIndexEnsured;

        public FavoriteService(
            MongoDbService mongoDb,
            BookService bookService)
        {
            _favorites = mongoDb.Database
                .GetCollection<FavoriteBook>("favorites");
            _bookService = bookService;
        }

        public async Task<List<FavoriteBook>> GetByUserIdAsync(string userId)
        {
            if (!ObjectId.TryParse(userId, out _))
            {
                return new List<FavoriteBook>();
            }

            return await _favorites.Find(x => x.UserId == userId)
                .SortByDescending(x => x.CreatedAt)
                .ToListAsync();
        }

        public async Task<(bool Success, string Message)> AddAsync(
            string userId,
            string bookId)
        {
            if (!ObjectId.TryParse(userId, out _) ||
                !ObjectId.TryParse(bookId, out _))
            {
                return (false, "Tài khoản hoặc mã sách không hợp lệ.");
            }

            var book = await _bookService.GetByIdAsync(bookId);
            if (book == null || !book.IsActive)
            {
                return (false, "Sách không tồn tại hoặc đã ngừng kinh doanh.");
            }

            await EnsureUniqueIndexAsync();
            var filter = Builders<FavoriteBook>.Filter.And(
                Builders<FavoriteBook>.Filter.Eq(x => x.UserId, userId),
                Builders<FavoriteBook>.Filter.Eq(x => x.BookId, bookId));
            await _favorites.UpdateOneAsync(
                filter,
                Builders<FavoriteBook>.Update
                    .SetOnInsert(x => x.UserId, userId)
                    .SetOnInsert(x => x.BookId, bookId)
                    .SetOnInsert(x => x.CreatedAt, DateTime.UtcNow),
                new UpdateOptions { IsUpsert = true });

            return (true, "Đã thêm sách vào danh sách yêu thích.");
        }

        private async Task EnsureUniqueIndexAsync()
        {
            if (_uniqueIndexEnsured)
                return;

            await _indexLock.WaitAsync();
            try
            {
                if (_uniqueIndexEnsured)
                    return;

                var keys = Builders<FavoriteBook>.IndexKeys
                    .Ascending(x => x.UserId)
                    .Ascending(x => x.BookId);
                await _favorites.Indexes.CreateOneAsync(
                    new CreateIndexModel<FavoriteBook>(
                        keys,
                        new CreateIndexOptions { Unique = true }));
                _uniqueIndexEnsured = true;
            }
            finally
            {
                _indexLock.Release();
            }
        }

        public async Task<bool> RemoveAsync(string userId, string bookId)
        {
            if (!ObjectId.TryParse(userId, out _) ||
                !ObjectId.TryParse(bookId, out _))
            {
                return false;
            }

            var result = await _favorites.DeleteOneAsync(
                x => x.UserId == userId && x.BookId == bookId);
            return result.DeletedCount > 0;
        }
    }
}
