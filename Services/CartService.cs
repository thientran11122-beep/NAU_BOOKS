
using MongoDB.Bson;
using MongoDB.Driver;
using Microsoft.Extensions.Localization;
using NAU_BOOKS.Web;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public class CartService
    {
        private readonly IMongoCollection<Cart> _carts;
        private readonly BookService _bookService;
        private readonly IStringLocalizer<SharedResource> _localizer;
        private readonly SemaphoreSlim _userIndexLock = new(1, 1);
        private volatile bool _userIndexEnsured;

        public CartService(
            MongoDbService mongoDbService,
            BookService bookService,
            IStringLocalizer<SharedResource> localizer)
        {
            _carts = mongoDbService.Database
                .GetCollection<Cart>("carts");

            _bookService = bookService;
            _localizer = localizer;
        }

        // 1. Kiểm tra UserId
        private static bool IsValidUserId(string userId)
        {
            return !string.IsNullOrWhiteSpace(userId)
                   && ObjectId.TryParse(userId, out _);
        }

        // 2. Lấy giỏ hàng của tài khoản
        public async Task<Cart> GetCartAsync(string userId)
        {
            if (!IsValidUserId(userId))
                throw new ArgumentException(_localizer["Cart.Error.InvalidAccount"]);

            var cart = await _carts
                .Find(x => x.UserId == userId)
                .FirstOrDefaultAsync();

            return cart ?? new Cart
            {
                UserId = userId,
                Items = new List<CartItem>()
            };
        }

        // 3. Thêm sách vào giỏ hàng
        public async Task<(bool Success, string Message)> AddItemAsync(
            string userId,
            string bookId,
            int quantity = 1)
        {
            if (!IsValidUserId(userId))
                return (false, _localizer["Cart.Error.InvalidAccount"]);

            if (!ObjectId.TryParse(bookId, out _))
                return (false, _localizer["Cart.Error.InvalidBookId"]);

            if (quantity <= 0)
                return (false, _localizer["Cart.Error.InvalidQuantity"]);

            var book = await _bookService.GetByIdAsync(bookId);

            if (book == null || !book.IsActive)
                return (false, _localizer["Cart.Error.BookUnavailable"]);

            if (book.Stock <= 0)
                return (false, _localizer["Product.OutOfStock"]);

            var cart = await GetCartAsync(userId);

            var existingItem = cart.Items
                .FirstOrDefault(x => x.BookId == bookId);

            int currentQuantity = existingItem?.Quantity ?? 0;
            int newQuantity = currentQuantity + quantity;

            if (newQuantity > book.Stock)
            {
                return (
                    false,
                    _localizer["Cart.Error.StockLimit", book.Stock]
                );
            }

            if (existingItem != null)
            {
                existingItem.Quantity = newQuantity;
            }
            else
            {
                cart.Items.Add(new CartItem
                {
                    BookId = bookId,
                    Quantity = quantity,
                    AddedAt = DateTime.UtcNow
                });
            }

            cart.UpdatedAt = DateTime.UtcNow;

            await SaveCartAsync(cart);

            return (true, _localizer["Cart.Success.Added"]);
        }

public async Task<(bool Success, string Message)> UpdateQuantityAsync(
    string userId,
    string bookId,
    int quantity)
{
    if (string.IsNullOrWhiteSpace(userId) ||
        !MongoDB.Bson.ObjectId.TryParse(userId, out _))
    {
        return (false, _localizer["Cart.Error.InvalidAccount"]);
    }

    if (string.IsNullOrWhiteSpace(bookId) ||
        !MongoDB.Bson.ObjectId.TryParse(bookId, out _))
    {
        return (false, _localizer["Cart.Error.InvalidProduct"]);
    }

    if (quantity < 1)
    {
        return (false, _localizer["Cart.Error.PositiveQuantity"]);
    }

    var book = await _bookService.GetByIdAsync(bookId);

    if (book == null || !book.IsActive)
    {
        return (false, _localizer["Cart.Error.ProductUnavailable"]);
    }

    if (quantity > book.Stock)
    {
        return (false, _localizer["Cart.Error.QuantityStockLimit", book.Stock]);
    }

    var cart = await GetCartAsync(userId);

    var item = cart.Items.FirstOrDefault(x => x.BookId == bookId);

    if (item == null)
    {
        return (false, _localizer["Cart.Error.ProductNotInCart"]);
    }

    item.Quantity = quantity;
    cart.UpdatedAt = DateTime.UtcNow;

    await SaveCartAsync(cart);

    return (true, _localizer["Cart.Success.QuantityUpdated"]);
}

        // 5. Xóa một sản phẩm khỏi giỏ hàng
        public async Task<bool> RemoveItemAsync(
            string userId,
            string bookId)
        {
            if (!IsValidUserId(userId)
                || !ObjectId.TryParse(bookId, out _))
                return false;

            var cart = await GetCartAsync(userId);

            var item = cart.Items
                .FirstOrDefault(x => x.BookId == bookId);

            if (item == null)
                return false;

            cart.Items.Remove(item);
            cart.UpdatedAt = DateTime.UtcNow;

            await SaveCartAsync(cart);

            return true;
        }

        // 6. Xóa toàn bộ giỏ hàng
        public async Task ClearCartAsync(string userId)
        {
            if (!IsValidUserId(userId))
                return;

            var cart = await GetCartAsync(userId);

            cart.Items.Clear();
            cart.AppliedVoucherCode = null;
            cart.UpdatedAt = DateTime.UtcNow;

            await SaveCartAsync(cart);
        }

        public async Task<bool> SetAppliedVoucherCodeAsync(
            string userId,
            string? code)
        {
            if (!IsValidUserId(userId))
                return false;

            var cart = await GetCartAsync(userId);
            cart.AppliedVoucherCode = string.IsNullOrWhiteSpace(code)
                ? null
                : code.Trim().ToUpperInvariant();
            cart.UpdatedAt = DateTime.UtcNow;
            await SaveCartAsync(cart);
            return true;
        }

        // 7. Đếm tổng số sản phẩm trong giỏ
        public async Task<int> GetItemCountAsync(string userId)
        {
            if (!IsValidUserId(userId))
                return 0;

            var cart = await GetCartAsync(userId);

            return cart.Items.Sum(x => x.Quantity);
        }

        // 8. Lưu giỏ hàng vào MongoDB
        private async Task SaveCartAsync(Cart cart)
        {
            await EnsureUniqueUserIndexAsync();
            cart.UpdatedAt = DateTime.UtcNow;

            var filter = Builders<Cart>.Filter
                .Eq(x => x.UserId, cart.UserId);

            var existingCart = await _carts
                .Find(filter)
                .FirstOrDefaultAsync();

            if (existingCart == null)
            {
                cart.Id = null;

                try
                {
                    await _carts.InsertOneAsync(cart);
                }
                catch (MongoWriteException ex)
                    when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                {
                    // Một yêu cầu khác vừa tạo giỏ hàng cho tài khoản.
                    // Cập nhật lại giỏ hàng đã tồn tại.
                    await _carts.ReplaceOneAsync(
                        filter,
                        cart,
                        new ReplaceOptions { IsUpsert = true }
                    );
                }
            }
            else
            {
                cart.Id = existingCart.Id;

                await _carts.ReplaceOneAsync(
                    filter,
                    cart,
                    new ReplaceOptions { IsUpsert = true }
                );
            }
        }

        private async Task EnsureUniqueUserIndexAsync()
        {
            if (_userIndexEnsured)
                return;

            await _userIndexLock.WaitAsync();
            try
            {
                if (_userIndexEnsured)
                    return;

                var indexKeys = Builders<Cart>.IndexKeys
                    .Ascending(x => x.UserId);
                await _carts.Indexes.CreateOneAsync(
                    new CreateIndexModel<Cart>(
                        indexKeys,
                        new CreateIndexOptions { Unique = true }));
                _userIndexEnsured = true;
            }
            finally
            {
                _userIndexLock.Release();
            }
        }
    }
}
