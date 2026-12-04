using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public class BookReviewService
    {
        private readonly IMongoCollection<BookReview> _reviews;
        private readonly OrderService _orderService;
        private readonly SemaphoreSlim _indexLock = new(1, 1);
        private volatile bool _uniqueIndexEnsured;

        public BookReviewService(
            MongoDbService mongoDb,
            OrderService orderService)
        {
            _reviews = mongoDb.Database.GetCollection<BookReview>("book_reviews");
            _orderService = orderService;
        }

        public async Task<List<BookReview>> GetForBookAsync(string bookId)
        {
            if (!ObjectId.TryParse(bookId, out _))
                return new List<BookReview>();

            return await _reviews.Find(x => x.BookId == bookId)
                .SortByDescending(x => x.CreatedAt)
                .ToListAsync();
        }

        public async Task<IReadOnlyDictionary<string, (double AverageRating, int ReviewCount)>>
            GetRatingSummariesAsync(IEnumerable<string> bookIds)
        {
            var validBookIds = bookIds
                .Where(bookId => ObjectId.TryParse(bookId, out _))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (validBookIds.Count == 0)
            {
                return new Dictionary<string, (double AverageRating, int ReviewCount)>(
                    StringComparer.Ordinal);
            }

            var summaries = await _reviews
                .Aggregate()
                .Match(review => validBookIds.Contains(review.BookId))
                .Group(
                    review => review.BookId,
                    group => new
                    {
                        BookId = group.Key,
                        AverageRating = group.Average(review => review.Rating),
                        ReviewCount = group.Count()
                    })
                .ToListAsync();

            return summaries.ToDictionary(
                summary => summary.BookId,
                summary => (summary.AverageRating, summary.ReviewCount),
                StringComparer.Ordinal);
        }

        public async Task<BookReview?> GetForCustomerAsync(
            string bookId,
            string userId)
        {
            if (!ObjectId.TryParse(bookId, out _) ||
                !ObjectId.TryParse(userId, out _))
            {
                return null;
            }

            return await _reviews.Find(
                    x => x.BookId == bookId && x.UserId == userId)
                .FirstOrDefaultAsync();
        }

        public async Task<bool> HasVerifiedPurchaseAsync(
            string bookId,
            string userId)
        {
            if (!ObjectId.TryParse(bookId, out _) ||
                !ObjectId.TryParse(userId, out _))
            {
                return false;
            }

            var orders = await _orderService.GetByUserIdAsync(userId);
            return orders.Any(order =>
                string.Equals(order.Status, "Đã giao hàng", StringComparison.Ordinal) &&
                order.Items?.Any(item => item.BookId == bookId) == true);
        }

        public async Task<(bool Success, string Message)> SubmitAsync(
            string bookId,
            string userId,
            string customerName,
            int rating,
            string comment)
        {
            if (!ObjectId.TryParse(bookId, out _) ||
                !ObjectId.TryParse(userId, out _))
            {
                return (false, "Thông tin sách hoặc tài khoản không hợp lệ.");
            }

            var normalizedComment = comment?.Trim() ?? string.Empty;
            var normalizedName = customerName?.Trim() ?? string.Empty;
            if (rating is < 1 or > 5 ||
                normalizedComment.Length is < 10 or > 2000 ||
                normalizedName.Length == 0)
            {
                return (false, "Vui lòng kiểm tra tên, số sao và nội dung đánh giá.");
            }

            if (!await HasVerifiedPurchaseAsync(bookId, userId))
            {
                return (
                    false,
                    "Chỉ khách hàng đã nhận sách trong đơn hàng đã giao mới có thể đánh giá.");
            }

            await EnsureUniqueIndexAsync();

            var now = DateTime.UtcNow;
            var filter = Builders<BookReview>.Filter.And(
                Builders<BookReview>.Filter.Eq(x => x.BookId, bookId),
                Builders<BookReview>.Filter.Eq(x => x.UserId, userId));
            await _reviews.UpdateOneAsync(
                filter,
                Builders<BookReview>.Update
                    .Set(x => x.CustomerName, NormalizeCustomerName(normalizedName))
                    .Set(x => x.Rating, rating)
                    .Set(x => x.Comment, normalizedComment)
                    .Set(x => x.UpdatedAt, now)
                    .SetOnInsert(x => x.BookId, bookId)
                    .SetOnInsert(x => x.UserId, userId)
                    .SetOnInsert(x => x.CreatedAt, now),
                new UpdateOptions { IsUpsert = true });

            return (true, "Đánh giá sách đã được lưu.");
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

                var keys = Builders<BookReview>.IndexKeys
                    .Ascending(x => x.BookId)
                    .Ascending(x => x.UserId);
                await _reviews.Indexes.CreateOneAsync(
                    new CreateIndexModel<BookReview>(
                        keys,
                        new CreateIndexOptions
                        {
                            Name = "bookId_1_userId_1",
                            Unique = true
                        }));
                _uniqueIndexEnsured = true;
            }
            finally
            {
                _indexLock.Release();
            }
        }

        private static string NormalizeCustomerName(string? name)
        {
            var value = name?.Trim() ?? string.Empty;
            return value.Length > 100 ? value[..100] : value;
        }
    }
}
