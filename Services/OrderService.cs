
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Localization;
using NAU_BOOKS.Web;

namespace NAU_BOOKS.Web.Services
{
    public class OrderService
    {
        private readonly IMongoCollection<Order> _orders;
        private readonly IMongoCollection<Book> _books;
        private readonly CartService _cartService;
        private readonly FlashSaleService _flashSaleService;
        private readonly ILogger<OrderService> _logger;
        private readonly IStringLocalizer<SharedResource> _localizer;
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _checkoutLocks =
            new(StringComparer.Ordinal);

        public OrderService(
            MongoDbService mongoDbService,
            CartService cartService,
            FlashSaleService flashSaleService,
            ILogger<OrderService> logger,
            IStringLocalizer<SharedResource> localizer)
        {
            _orders = mongoDbService.Database
                .GetCollection<Order>("orders");

            _books = mongoDbService.Database
                .GetCollection<Book>("books");

            _cartService = cartService;
            _flashSaleService = flashSaleService;
            _logger = logger;
            _localizer = localizer;
        }

        // ==========================================
        // TẠO ĐƠN HÀNG
        // ==========================================
        public async Task<(bool Success, string Message, Order? Data)>
            CreateOrderAsync(string userId, CheckoutViewModel model)
        {
            if (!ObjectId.TryParse(userId, out _))
            {
                return (false, _localizer["Order.Error.InvalidAccount"], null);
            }

            if (model == null)
            {
                return (false, _localizer["Order.Error.InvalidRequest"], null);
            }

            var checkoutLock = _checkoutLocks.GetOrAdd(
                userId,
                _ => new SemaphoreSlim(1, 1)
            );

            await checkoutLock.WaitAsync();

            try
            {
                return await CreateOrderLockedAsync(userId, model);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Lỗi kiểm tra giỏ hàng hoặc chuẩn bị đơn hàng. UserId: {UserId}",
                    userId
                );

                return (
                    false,
                    _localizer["Order.Error.PrepareUnavailable"],
                    null
                );
            }
            finally
            {
                checkoutLock.Release();
            }
        }

        private async Task<(bool Success, string Message, Order? Data)>
            CreateOrderLockedAsync(string userId, CheckoutViewModel model)
        {
            if (string.IsNullOrWhiteSpace(model.CustomerName) ||
                string.IsNullOrWhiteSpace(model.Phone) ||
                string.IsNullOrWhiteSpace(model.Address) ||
                string.IsNullOrWhiteSpace(model.Province) ||
                string.IsNullOrWhiteSpace(model.Ward))
            {
                return (
                    false,
                    _localizer["Order.Error.DeliveryRequired"],
                    null
                );
            }

            if (model.PaymentMethod != "COD" &&
                model.PaymentMethod != "BankTransfer")
            {
                return (
                    false,
                    _localizer["Order.Error.InvalidPaymentMethod"],
                    null
                );
            }

            var cart = await _cartService.GetCartAsync(userId);

            if (cart.Items == null || cart.Items.Count == 0)
            {
                return (false, _localizer["Cart.Error.Empty"], null);
            }

            var order = new Order
            {
                Id = ObjectId.GenerateNewId().ToString(),
                OrderCode = GenerateOrderCode(),

                UserId = userId,
                CustomerName = model.CustomerName.Trim(),
                Phone = model.Phone.Trim(),
                Email = model.Email?.Trim() ?? string.Empty,

                Address = model.Address.Trim(),
                Province = model.Province.Trim(),
                Ward = model.Ward.Trim(),

                Note = model.Note?.Trim() ?? string.Empty,

                PaymentMethod = model.PaymentMethod,
                PaymentStatus = "Chưa thanh toán",
                Status = "Chờ xác nhận",

                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            var flashSaleOffers = new Dictionary<string, FlashSaleOffer>(
                StringComparer.Ordinal);

            // Đọc giá và thông tin sách trực tiếp từ MongoDB.
            // Không tin tưởng giá do trình duyệt gửi lên.
            foreach (var item in cart.Items)
            {
                if (!ObjectId.TryParse(item.BookId, out _) ||
                    item.Quantity < 1)
                {
                    return (
                        false,
                        _localizer["Order.Error.InvalidCartItem"],
                        null
                    );
                }

                var book = await _books.Find(
                    x => x.Id == item.BookId && x.IsActive
                ).FirstOrDefaultAsync();

                if (book == null)
                {
                    return (
                        false,
                        _localizer["Order.Error.BookUnavailable"],
                        null
                    );
                }

                if (book.Stock < item.Quantity)
                {
                    return (
                        false,
                        _localizer["Order.Error.StockLimit", book.Title, book.Stock],
                        null
                    );
                }

                var offer = await _flashSaleService.GetActiveOfferForBookAsync(
                    book.Id!,
                    book.Price,
                    DateTime.UtcNow);

                if (offer?.RemainingQuantity is int remaining &&
                    item.Quantity > remaining)
                {
                    return (
                        false,
                        remaining == 0
                            ? _localizer["Order.Error.FlashSaleSoldOut", book.Title]
                            : _localizer["Order.Error.FlashSaleLimit", book.Title, remaining],
                        null
                    );
                }

                if (offer != null)
                    flashSaleOffers[book.Id!] = offer;

                order.Items.Add(new OrderItem
                {
                    BookId = book.Id!,
                    Title = book.Title,
                    Author = book.Author,
                    ImageUrl = book.ImageUrl,
                    Price = offer?.FlashPrice ?? book.Price,
                    FlashSaleId = offer?.FlashSaleId,
                    FlashSaleName = offer?.Name,
                    Quantity = item.Quantity
                });
            }

            order.TotalAmount = order.Items.Sum(
                x => x.Price * x.Quantity
            );

            // Danh sách sản phẩm đã trừ kho.
            var reservedItems = new List<OrderItem>();
            var reservedFlashSaleItems = new List<OrderItem>();

            // Đánh dấu đơn hàng đã lưu thành công.
            bool orderSaved = false;

            try
            {
                // BƯỚC 1: Trừ kho có điều kiện.
                // MongoDB chỉ trừ nếu sản phẩm vẫn còn đủ số lượng.
                foreach (var item in order.Items)
                {
                    var filter = Builders<Book>.Filter.And(
                        Builders<Book>.Filter.Eq(
                            x => x.Id,
                            item.BookId
                        ),
                        Builders<Book>.Filter.Eq(
                            x => x.IsActive,
                            true
                        ),
                        Builders<Book>.Filter.Gte(
                            x => x.Stock,
                            item.Quantity
                        ),
                        item.FlashSaleId == null
                            ? Builders<Book>.Filter.Empty
                            : Builders<Book>.Filter.Gt(x => x.Price, item.Price)
                    );

                    var update = Builders<Book>.Update
                        .Inc(x => x.Stock, -item.Quantity)
                        .Inc(x => x.Sold, item.Quantity);

                    var updatedBook = await _books.FindOneAndUpdateAsync(
                        filter,
                        update,
                        new FindOneAndUpdateOptions<Book>
                        {
                            ReturnDocument = ReturnDocument.After
                        }
                    );

                    if (updatedBook == null)
                    {
                        var restored = await RestoreReservationsSafelyAsync(
                            reservedItems,
                            reservedFlashSaleItems,
                            order.OrderCode);

                        if (!restored)
                        {
                            return (
                                false,
                                _localizer["Order.Error.ReservationRollbackFailed"],
                                null
                            );
                        }

                        return (
                            false,
                            _localizer["Order.Error.BookChanged", item.Title],
                            null
                        );
                    }

                    reservedItems.Add(item);

                    if (item.FlashSaleId != null)
                    {
                        var offer = flashSaleOffers[item.BookId];
                        var saleReserved = await _flashSaleService
                            .TryReserveQuantityAsync(
                                offer,
                                item.Quantity);

                        if (!saleReserved)
                        {
                            var restored = await RestoreReservationsSafelyAsync(
                                reservedItems,
                                reservedFlashSaleItems,
                                order.OrderCode);

                            if (!restored)
                            {
                                return (
                                    false,
                                    _localizer["Order.Error.ReservationRollbackFailed"],
                                    null
                                );
                            }

                            return (
                                false,
                                _localizer["Order.Error.FlashSaleEnded", item.Title],
                                null
                            );
                        }

                        reservedFlashSaleItems.Add(item);
                    }
                }

                // BƯỚC 2: Lưu đơn hàng vào MongoDB.
                if (string.IsNullOrWhiteSpace(order.OrderCode))
                {
                    throw new InvalidOperationException(
                        "Không thể lưu đơn hàng với mã đơn hàng rỗng."
                    );
                }

                await InsertOrderWithRetryAsync(order);

                orderSaved = true;

                // BƯỚC 3: Chỉ xóa giỏ hàng sau khi đơn hàng đã lưu.
                try
                {
                    await _cartService.ClearCartAsync(userId);
                }
                catch (Exception cartEx)
                {
                    // Đơn hàng đã lưu nên không được hoàn kho.
                    // Ghi log để xử lý giỏ hàng còn sót lại.
                    _logger.LogError(
                        cartEx,
                        "Đơn hàng {OrderCode} đã lưu nhưng không thể xóa giỏ hàng của {UserId}",
                        order.OrderCode,
                        userId
                    );
                }

                return (
                    true,
                    _localizer["Order.Success", order.OrderCode],
                    order
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Lỗi tạo đơn hàng. UserId: {UserId}, OrderCode: {OrderCode}",
                    userId,
                    order.OrderCode
                );

                if (!orderSaved)
                {
                    try
                    {
                        var persistedOrder = await _orders
                            .Find(x => x.Id == order.Id)
                            .FirstOrDefaultAsync();

                        if (persistedOrder != null)
                        {
                            _logger.LogWarning(
                                "Insert đơn hàng {OrderCode} báo lỗi nhưng đơn đã tồn tại với ID {OrderId}; giữ nguyên tồn kho đã trừ.",
                                order.OrderCode,
                                order.Id
                            );

                            try
                            {
                                await _cartService.ClearCartAsync(userId);
                            }
                            catch (Exception cartEx)
                            {
                                _logger.LogError(
                                    cartEx,
                                    "Đơn hàng {OrderCode} đã lưu nhưng không thể xóa giỏ hàng của {UserId}",
                                    order.OrderCode,
                                    userId
                                );
                            }

                            return (
                                true,
                                _localizer["Order.Success", persistedOrder.OrderCode],
                                persistedOrder
                            );
                        }

                        var restored = await RestoreReservationsSafelyAsync(
                            reservedItems,
                            reservedFlashSaleItems,
                            order.OrderCode);

                        if (!restored)
                        {
                            return (
                                false,
                                _localizer["Order.Error.ReservationRollbackFailed"],
                                null
                            );
                        }
                    }
                    catch (Exception restoreEx)
                    {
                        _logger.LogCritical(
                            restoreEx,
                            "Không thể xác minh hoặc hoàn kho an toàn cho đơn hàng {OrderCode}, ID {OrderId}. Cần đối soát thủ công.",
                            order.OrderCode,
                            order.Id
                        );

                        return (
                            false,
                            _localizer["Order.Error.UncertainState"],
                            null
                        );
                    }
                }

                if (ex is OrderCodeCollisionException)
                {
                    return (
                        false,
                        _localizer["Order.Error.CodeRetriesExhausted"],
                        null
                    );
                }

                return (
                    false,
                    _localizer["Order.Error.CreateFailed"],
                    null
                );
            }
        }

        private async Task<bool> RestoreReservationsSafelyAsync(
            List<OrderItem> stockItems,
            List<OrderItem> flashSaleItems,
            string orderCode)
        {
            bool restored = true;
            try
            {
                await RestoreStockAsync(stockItems);
            }
            catch (Exception restoreEx)
            {
                _logger.LogCritical(
                    restoreEx,
                    "Không thể hoàn kho đầy đủ cho đơn hàng {OrderCode}; cần đối soát tồn kho.",
                    orderCode
                );
                restored = false;
            }

            foreach (var item in flashSaleItems)
            {
                try
                {
                    if (item.FlashSaleId == null ||
                        !await _flashSaleService.ReleaseReservedQuantityAsync(
                            item.FlashSaleId,
                            item.BookId,
                            item.Quantity))
                    {
                        throw new InvalidOperationException(
                            $"Không thể hoàn hạn mức Flash Sale cho sách {item.BookId}.");
                    }
                }
                catch (Exception restoreEx)
                {
                    _logger.LogCritical(
                        restoreEx,
                        "Không thể hoàn hạn mức Flash Sale cho đơn hàng {OrderCode}, sách {BookId}.",
                        orderCode,
                        item.BookId);
                    restored = false;
                }
            }

            return restored;
        }
        private async Task InsertOrderWithRetryAsync(Order order)
        {
            const int maxAttempts = 3;

            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                if (string.IsNullOrWhiteSpace(order.OrderCode))
                {
                    throw new InvalidOperationException(
                        "Không thể lưu đơn hàng với mã đơn hàng rỗng."
                    );
                }

                _logger.LogInformation(
                    "Đang lưu đơn hàng với OrderCode {OrderCode}, lần thử {Attempt}/{MaxAttempts}",
                    order.OrderCode,
                    attempt,
                    maxAttempts
                );

                try
                {
                    await _orders.InsertOneAsync(order);
                    return;
                }
                catch (MongoWriteException ex)
                {
                    var indexName =
                        await GetDuplicateOrderCodeIndexNameAsync(ex);

                    if (indexName == null)
                    {
                        throw;
                    }

                    if (attempt == maxAttempts)
                    {
                        _logger.LogError(
                            ex,
                            "Mã đơn hàng {OrderCode} tiếp tục bị trùng tại unique index {IndexName} sau {MaxAttempts} lần thử.",
                            order.OrderCode,
                            indexName,
                            maxAttempts
                        );

                        throw new OrderCodeCollisionException(indexName, ex);
                    }

                    var previousCode = order.OrderCode;
                    order.OrderCode = GenerateOrderCode();

                    _logger.LogWarning(
                        ex,
                        "Mã đơn hàng {OrderCode} trùng tại unique index {IndexName}; tạo mã mới để thử lại lần {NextAttempt}/{MaxAttempts}.",
                        previousCode,
                        indexName,
                        attempt + 1,
                        maxAttempts
                    );
                }
                catch (MongoCommandException ex)
                {
                    var indexName =
                        await GetDuplicateOrderCodeIndexNameAsync(ex);

                    if (indexName == null)
                    {
                        throw;
                    }

                    if (attempt == maxAttempts)
                    {
                        _logger.LogError(
                            ex,
                            "Mã đơn hàng {OrderCode} tiếp tục bị trùng tại unique index {IndexName} sau {MaxAttempts} lần thử.",
                            order.OrderCode,
                            indexName,
                            maxAttempts
                        );

                        throw new OrderCodeCollisionException(indexName, ex);
                    }

                    var previousCode = order.OrderCode;
                    order.OrderCode = GenerateOrderCode();

                    _logger.LogWarning(
                        ex,
                        "Mã đơn hàng {OrderCode} trùng tại unique index {IndexName}; tạo mã mới để thử lại lần {NextAttempt}/{MaxAttempts}.",
                        previousCode,
                        indexName,
                        attempt + 1,
                        maxAttempts
                    );
                }
            }
        }

        private async Task<string?> GetDuplicateOrderCodeIndexNameAsync(
            Exception exception)
        {
            string message;

            switch (exception)
            {
                case MongoWriteException writeException
                    when writeException.WriteError?.Category ==
                         ServerErrorCategory.DuplicateKey &&
                         writeException.WriteError.Code == 11000:
                    message = writeException.WriteError.Message;
                    break;

                case MongoCommandException commandException
                    when commandException.Code == 11000:
                    message = commandException.Message;
                    break;

                default:
                    return null;
            }

            var indexName = ExtractIndexName(message);

            if (indexName == null)
            {
                _logger.LogWarning(
                    "MongoDB reported duplicate-key code 11000, but the affected index could not be identified. No order-code retry will be made."
                );
                return null;
            }

            try
            {
                var cursor = await _orders.Indexes.ListAsync();
                var indexes = await cursor.ToListAsync();
                var index = indexes.FirstOrDefault(
                    item => item.TryGetValue("name", out var name) &&
                            name.IsString &&
                            name.AsString == indexName
                );

                if (index == null ||
                    !index.TryGetValue("unique", out var unique) ||
                    !unique.IsBoolean ||
                    !unique.AsBoolean ||
                    !index.TryGetValue("key", out var key) ||
                    !key.IsBsonDocument)
                {
                    _logger.LogWarning(
                        "Duplicate-key index {IndexName} was not found as a unique index; no order-code retry will be made.",
                        indexName
                    );
                    return null;
                }

                var keys = key.AsBsonDocument;

                if (keys.ElementCount != 1 ||
                    (!keys.TryGetValue("orderCode", out var direction) &&
                     !keys.TryGetValue("code", out direction)) ||
                    !direction.IsNumeric ||
                    direction.ToInt32() != 1)
                {
                    _logger.LogWarning(
                        "Duplicate-key index {IndexName} is not a unique ascending index on orderCode or its legacy code field alone; no order-code retry will be made.",
                        indexName
                    );
                    return null;
                }

                _logger.LogWarning(
                    "Confirmed duplicate on unique MongoDB index {IndexName} with key {IndexKey}.",
                    indexName,
                    keys
                );
                return indexName;
            }
            catch (Exception indexException)
            {
                _logger.LogError(
                    indexException,
                    "Could not verify duplicate-key index {IndexName}; no order-code retry will be made.",
                    indexName
                );
                return null;
            }
        }

        private static string? ExtractIndexName(string message)
        {
            var match = Regex.Match(
                message,
                @"\bindex:\s*(?<name>[^\s]+)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
            );

            return match.Success ? match.Groups["name"].Value : null;
        }

        private sealed class OrderCodeCollisionException : Exception
        {
            public OrderCodeCollisionException(
                string indexName,
                Exception innerException)
                : base(
                    $"OrderCode conflicts with unique index '{indexName}'.",
                    innerException)
            {
            }
        }

        // ==========================================
        // TẠO MÃ ĐƠN HÀNG
        // ==========================================
        private static string GenerateOrderCode()
        {
            return "NB" +
                   DateTime.UtcNow.ToString("yyyyMMddHHmmss") +
                   Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();
        }

        // ==========================================
        // HOÀN LẠI TỒN KHO
        // ==========================================
        private async Task RestoreStockAsync(List<OrderItem> items)
        {
            foreach (var item in items)
            {
                var filter = Builders<Book>.Filter.Eq(
                    x => x.Id,
                    item.BookId
                );

                var update = Builders<Book>.Update
                    .Inc(x => x.Stock, item.Quantity)
                    .Inc(x => x.Sold, -item.Quantity);

                await _books.UpdateOneAsync(filter, update);
            }
        }

        // ==========================================
        // TỔNG HỢP SỐ SÁCH BÁN TRONG ĐƠN ĐÃ GIAO
        // ==========================================
        public async Task<IReadOnlyDictionary<string, long>>
            GetDeliveredSalesByBookAsync()
        {
            var pipeline = new[]
            {
                new BsonDocument("$match",
                    new BsonDocument("status", "Đã giao hàng")),
                new BsonDocument("$unwind",
                    new BsonDocument("path", "$items")),
                new BsonDocument("$project", new BsonDocument
                {
                    {
                        "bookId",
                        new BsonDocument("$convert", new BsonDocument
                        {
                            {
                                "input",
                                new BsonDocument("$ifNull", new BsonArray
                                {
                                    "$items.bookId",
                                    "$items.book"
                                })
                            },
                            { "to", "string" },
                            { "onError", string.Empty },
                            { "onNull", string.Empty }
                        })
                    },
                    {
                        "quantity",
                        new BsonDocument("$convert", new BsonDocument
                        {
                            { "input", "$items.quantity" },
                            { "to", "long" },
                            { "onError", 0 },
                            { "onNull", 0 }
                        })
                    }
                }),
                new BsonDocument("$match", new BsonDocument
                {
                    { "bookId", new BsonDocument("$ne", string.Empty) },
                    { "quantity", new BsonDocument("$gt", 0) }
                }),
                new BsonDocument("$group", new BsonDocument
                {
                    { "_id", "$bookId" },
                    { "quantitySold", new BsonDocument("$sum", "$quantity") }
                })
            };

            var results = await _orders
                .Aggregate<BsonDocument>(pipeline)
                .ToListAsync();
            var salesByBook = new Dictionary<string, long>(
                StringComparer.Ordinal);

            foreach (var result in results)
            {
                var bookId = result["_id"].AsString;
                var quantitySold = result["quantitySold"].ToInt64();
                if (ObjectId.TryParse(bookId, out _) && quantitySold > 0)
                    salesByBook[bookId] = quantitySold;
            }

            return salesByBook;
        }

        // ==========================================
        // LẤY ĐƠN HÀNG THEO ID
        // ==========================================
        public async Task<Order?> GetByIdAsync(string orderId)
        {
            if (!ObjectId.TryParse(orderId, out _))
            {
                return null;
            }

            return await _orders
                .Find(x => x.Id == orderId)
                .FirstOrDefaultAsync();
        }

        // ==========================================
        // LẤY DANH SÁCH ĐƠN HÀNG CỦA KHÁCH
        // ==========================================
        public async Task<List<Order>> GetByUserIdAsync(string userId)
        {
            if (!ObjectId.TryParse(userId, out _))
            {
                return new List<Order>();
            }

            var filter = Builders<Order>.Filter.Or(
                Builders<Order>.Filter.Eq(x => x.UserId, userId),
                Builders<Order>.Filter.Eq(x => x.LegacyUserId, userId));

            var orders = await _orders
                .Find(filter)
                .SortByDescending(x => x.CreatedAt)
                .ToListAsync();

            return orders
                .Where(x => x.OwnerId == userId)
                .ToList();
        }

        public async Task<(bool Success, string Message, Order? Data)>
            CancelByCustomerAsync(string userId, string orderId)
        {
            if (!ObjectId.TryParse(userId, out _) ||
                !ObjectId.TryParse(orderId, out _))
            {
                return (false, _localizer["Order.Error.InvalidOrder"], null);
            }

            var ownerFilter = Builders<Order>.Filter.Or(
                Builders<Order>.Filter.Eq(x => x.UserId, userId),
                Builders<Order>.Filter.Eq(x => x.LegacyUserId, userId));
            var order = await _orders.Find(
                    Builders<Order>.Filter.And(
                        Builders<Order>.Filter.Eq(x => x.Id, orderId),
                        ownerFilter))
                .FirstOrDefaultAsync();

            if (order == null || order.OwnerId != userId)
            {
                return (false, _localizer["Order.Error.NotFound"], null);
            }

            if (order.Status != "Chờ xác nhận")
            {
                return (
                    false,
                    _localizer["Order.Error.CancelPendingOnly"],
                    order);
            }

            if (!string.Equals(
                    order.PaymentStatus,
                    "Chưa thanh toán",
                    StringComparison.OrdinalIgnoreCase))
            {
                return (
                    false,
                    _localizer["Order.Error.AlreadyPaid"],
                    order);
            }

            var now = DateTime.UtcNow;
            var history = new OrderStatusHistory
            {
                Status = "Đã hủy",
                Note = "Khách hàng đã yêu cầu hủy đơn hàng.",
                UpdatedBy = "Khách hàng",
                UpdatedAt = now
            };

            var update = Builders<Order>.Update
                .Set(x => x.Status, "Đã hủy")
                .Set(x => x.UpdatedAt, now)
                .Push(x => x.StatusHistory, history);

            var unpaidFilter = Builders<Order>.Filter.Or(
                Builders<Order>.Filter.Eq(
                    x => x.PaymentStatus,
                    "Chưa thanh toán"),
                Builders<Order>.Filter.Exists("paymentStatus", false),
                Builders<Order>.Filter.Eq(x => x.PaymentStatus, string.Empty));
            var result = await _orders.UpdateOneAsync(
                Builders<Order>.Filter.And(
                    Builders<Order>.Filter.Eq(x => x.Id, orderId),
                    ownerFilter,
                    Builders<Order>.Filter.Eq(x => x.Status, "Chờ xác nhận"),
                    unpaidFilter),
                update);

            if (result.ModifiedCount == 0)
            {
                return (
                    false,
                    _localizer["Order.Error.StatusChanged"],
                    null);
            }

            order.Status = "Đã hủy";
            order.UpdatedAt = now;
            order.StatusHistory ??= new List<OrderStatusHistory>();
            order.StatusHistory.Add(history);

            try
            {
                foreach (var item in order.Items)
                {
                    var stockResult = await _books.UpdateOneAsync(
                        x => x.Id == item.BookId,
                        Builders<Book>.Update
                            .Inc(x => x.Stock, item.Quantity)
                            .Inc(x => x.Sold, -item.Quantity));

                    if (stockResult.MatchedCount == 0)
                    {
                        throw new InvalidOperationException(
                            $"Không tìm thấy sách {item.BookId} để hoàn tồn kho.");
                    }

                    if (item.FlashSaleId != null &&
                        !await _flashSaleService.ReleaseReservedQuantityAsync(
                            item.FlashSaleId,
                            item.BookId,
                            item.Quantity))
                    {
                        throw new InvalidOperationException(
                            $"Không thể hoàn hạn mức Flash Sale cho sách {item.BookId}.");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogCritical(
                    ex,
                    "Đơn hàng {OrderCode} đã hủy nhưng hoàn tồn kho chưa hoàn tất. UserId: {UserId}",
                    order.OrderCode,
                    userId);

                return (
                    true,
                    _localizer["Order.Error.CancelledStockReview"],
                    order);
            }

            return (true, _localizer["Order.Success.Cancelled"], order);
        }
    }
}
