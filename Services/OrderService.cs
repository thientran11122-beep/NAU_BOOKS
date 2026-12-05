
using System.Collections.Concurrent;
using System.Security.Cryptography;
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
        private readonly VoucherService _voucherService;
        private readonly SiteSettingsService _siteSettingsService;
        private readonly CustomerVoucherService _customerVoucherService;
        private readonly MembershipService _membershipService;
        private readonly VietQrPaymentService _vietQrPaymentService;
        private readonly ZaloPayPaymentService _zaloPayPaymentService;
        private readonly MoMoPaymentService _moMoPaymentService;
        private readonly ILogger<OrderService> _logger;
        private readonly IStringLocalizer<SharedResource> _localizer;
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _checkoutLocks =
            new(StringComparer.Ordinal);

        public OrderService(
            MongoDbService mongoDbService,
            CartService cartService,
            FlashSaleService flashSaleService,
            VoucherService voucherService,
            SiteSettingsService siteSettingsService,
            CustomerVoucherService customerVoucherService,
            MembershipService membershipService,
            VietQrPaymentService vietQrPaymentService,
            ZaloPayPaymentService zaloPayPaymentService,
            MoMoPaymentService moMoPaymentService,
            ILogger<OrderService> logger,
            IStringLocalizer<SharedResource> localizer)
        {
            _orders = mongoDbService.Database
                .GetCollection<Order>("orders");

            _books = mongoDbService.Database
                .GetCollection<Book>("books");

            _cartService = cartService;
            _flashSaleService = flashSaleService;
            _voucherService = voucherService;
            _siteSettingsService = siteSettingsService;
            _customerVoucherService = customerVoucherService;
            _membershipService = membershipService;
            _vietQrPaymentService = vietQrPaymentService;
            _zaloPayPaymentService = zaloPayPaymentService;
            _moMoPaymentService = moMoPaymentService;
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

            var siteSettings = await _siteSettingsService.GetAsync();
            if (model.PaymentMethod == PaymentMethods.CashOnDelivery &&
                siteSettings?.CashOnDeliveryEnabled != true)
            {
                return (false, "Thanh toán COD hiện không được bật.", null);
            }

            if (model.PaymentMethod == PaymentMethods.BankTransfer &&
                !_vietQrPaymentService.IsConfigured(siteSettings))
            {
                return (
                    false,
                    "VietQR chưa được Admin bật hoặc cấu hình đầy đủ.",
                    null);
            }

            if (model.PaymentMethod == PaymentMethods.MoMo &&
                !_moMoPaymentService.IsPersonalQrAvailable(siteSettings))
            {
                return (false, "MoMo chưa được Admin bật hoặc chưa tải QR cá nhân.", null);
            }

            if (model.PaymentMethod == PaymentMethods.ZaloPay &&
                !_zaloPayPaymentService.IsPersonalQrAvailable(siteSettings))
            {
                return (false, "ZaloPay chưa được Admin bật hoặc chưa tải QR cá nhân.", null);
            }

            if (model.PaymentMethod != PaymentMethods.CashOnDelivery &&
                model.PaymentMethod != PaymentMethods.BankTransfer &&
                model.PaymentMethod != PaymentMethods.MoMo &&
                model.PaymentMethod != PaymentMethods.ZaloPay)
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
                PaymentStatus = model.PaymentMethod == PaymentMethods.CashOnDelivery
                    ? PaymentStatuses.Unpaid
                    : PaymentStatuses.Pending,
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
                    CategoryId = book.Category,
                    Price = offer?.FlashPrice ?? book.Price,
                    FlashSaleId = offer?.FlashSaleId,
                    FlashSaleName = offer?.Name,
                    Quantity = item.Quantity
                });
            }

            order.SubtotalAmount = order.Items.Sum(
                x => x.Price * x.Quantity
            );
            order.ShippingAmount = Math.Max(
                0,
                siteSettings?.ShippingFee ?? 0);

            Voucher? voucherToReserve = null;
            if (!string.IsNullOrWhiteSpace(cart.AppliedVoucherCode))
            {
                var voucherResult = await _voucherService.ValidateAsync(
                    cart.AppliedVoucherCode,
                    userId,
                    order.Items.Select(item => new VoucherLineItem
                    {
                        BookId = item.BookId,
                        CategoryId = item.CategoryId ?? string.Empty,
                        UnitPrice = item.Price,
                        Quantity = item.Quantity
                    }).ToList());

                if (!voucherResult.Success || voucherResult.Voucher == null)
                {
                    return (false, voucherResult.Message, null);
                }

                voucherToReserve = voucherResult.Voucher;
                order.VoucherId = voucherToReserve.Id;
                order.VoucherCode = voucherToReserve.Code;
                order.VoucherName = voucherToReserve.Name;
                order.VoucherDiscountAmount = voucherResult.DiscountAmount;
            }

            order.TotalAmount = Math.Max(
                0,
                order.SubtotalAmount +
                order.ShippingAmount -
                order.VoucherDiscountAmount);

            if (model.PaymentMethod != PaymentMethods.CashOnDelivery)
            {
                if (model.PaymentMethod == PaymentMethods.BankTransfer)
                {
                    var payment = _vietQrPaymentService.CreatePendingPayment(
                        order,
                        siteSettings);
                    if (!payment.Success || payment.Details == null)
                        return (false, payment.Message, null);

                    order.PaymentDetails = payment.Details;
                }
                else
                {
                    var now = DateTime.UtcNow;
                    var isMoMo = model.PaymentMethod == PaymentMethods.MoMo;
                    order.PaymentDetails = new OrderPaymentDetails
                    {
                        Provider = isMoMo ? "MoMoPersonalQr" : "ZaloPayPersonalQr",
                        Amount = order.TotalAmount,
                        Currency = "VND",
                        BankAccountName = isMoMo
                            ? siteSettings?.MoMoRecipientName
                            : siteSettings?.ZaloPayRecipientName,
                        TransferContent = order.OrderCode,
                        QrImageUrl = isMoMo
                            ? siteSettings?.MoMoQrImageUrl
                            : siteSettings?.ZaloPayQrImageUrl,
                        QrGenerationMode = "PersonalStaticQr",
                        CreatedAtUtc = now,
                        ExpiresAtUtc = now.AddHours(24)
                    };
                }

                order.PaymentHistory.Add(new PaymentStatusHistoryEntry
                {
                    Status = PaymentStatuses.Pending,
                    ChangedAtUtc = order.PaymentDetails.CreatedAtUtc,
                    ChangedBy = "System",
                    Note = "Đơn hàng chờ thanh toán."
                });
            }
            else
            {
                var now = DateTime.UtcNow;
                order.PaymentDetails = new OrderPaymentDetails
                {
                    Provider = "COD",
                    Amount = order.TotalAmount,
                    Currency = "VND",
                    CreatedAtUtc = now
                };
                order.PaymentHistory.Add(new PaymentStatusHistoryEntry
                {
                    Status = PaymentStatuses.Unpaid,
                    ChangedAtUtc = now,
                    ChangedBy = "System",
                    Note = "Đơn hàng thanh toán khi nhận hàng."
                });
            }

            // Danh sách sản phẩm đã trừ kho.
            var reservedItems = new List<OrderItem>();
            var reservedFlashSaleItems = new List<OrderItem>();

            // Đánh dấu đơn hàng đã lưu thành công.
            bool orderSaved = false;
            bool voucherReservationAttempted = false;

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

                if (voucherToReserve != null)
                {
                    voucherReservationAttempted = true;
                    var voucherReserved = await _voucherService
                        .TryReserveRedemptionAsync(
                            voucherToReserve,
                            userId,
                            order.Id!,
                            order.VoucherDiscountAmount);
                    if (!voucherReserved)
                    {
                        var restored = await RestoreReservationsSafelyAsync(
                            reservedItems,
                            reservedFlashSaleItems,
                            order.OrderCode);
                        return restored
                            ? (false, "Mã giảm giá vừa hết lượt hoặc thay đổi. Vui lòng kiểm tra lại.", null)
                            : (false, _localizer["Order.Error.ReservationRollbackFailed"], null);
                    }
                }

                await InsertOrderWithRetryAsync(order, siteSettings);

                orderSaved = true;

                if (order.PaymentMethod != PaymentMethods.CashOnDelivery)
                {
                    try
                    {
                        await CompletePaymentSetupAfterSaveAsync(
                            order,
                            siteSettings);
                    }
                    catch (Exception paymentSetupException)
                    {
                        _logger.LogError(
                            paymentSetupException,
                            "Đơn hàng {OrderCode} đã lưu nhưng không thể lưu thông tin QR thanh toán.",
                            order.OrderCode);
                        if (order.PaymentDetails?.Provider == "VietQR")
                        {
                            order.PaymentDetails.QrImageUrl =
                                _vietQrPaymentService.BuildFallbackQrImageUrl(
                                    order.PaymentDetails);
                            order.PaymentDetails.QrGenerationMode = "VietQrFallback";
                            order.PaymentDetails.SetupMessage =
                                "Không thể lưu kết quả VietQR API. QR dự phòng có thể dùng để chuyển khoản; Admin cần xác nhận thủ công.";
                        }
                    }
                }

                if (voucherToReserve != null)
                {
                    try
                    {
                        await _customerVoucherService.MarkRedeemedAsync(
                            userId,
                            voucherToReserve.Id!,
                            order.CreatedAt);
                    }
                    catch (Exception voucherWalletException)
                    {
                        _logger.LogError(
                            voucherWalletException,
                            "Đơn hàng {OrderCode} đã lưu nhưng không thể cập nhật ví voucher của {UserId}.",
                            order.OrderCode,
                            userId);
                    }
                }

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

                            if (persistedOrder.VoucherId != null)
                            {
                                try
                                {
                                    await _customerVoucherService.MarkRedeemedAsync(
                                        userId,
                                        persistedOrder.VoucherId,
                                        persistedOrder.CreatedAt);
                                }
                                catch (Exception voucherWalletException)
                                {
                                    _logger.LogError(
                                        voucherWalletException,
                                        "Đơn hàng {OrderCode} đã lưu nhưng không thể cập nhật ví voucher của {UserId}.",
                                        persistedOrder.OrderCode,
                                        userId);
                                }
                            }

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

                        if (voucherReservationAttempted &&
                            voucherToReserve?.Id != null &&
                            !await _voucherService.ReleaseRedemptionAsync(
                                voucherToReserve.Id,
                                order.Id!))
                        {
                            _logger.LogCritical(
                                "Không thể hoàn lượt voucher cho đơn hàng chưa lưu {OrderCode}, voucher {VoucherId}.",
                                order.OrderCode,
                                voucherToReserve.Id);
                            return (
                                false,
                                _localizer["Order.Error.UncertainState"],
                                null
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
        private async Task InsertOrderWithRetryAsync(
            Order order,
            SiteSettings? siteSettings)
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
                    RefreshPaymentSnapshotAfterOrderCodeChange(order, siteSettings);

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
                    RefreshPaymentSnapshotAfterOrderCodeChange(order, siteSettings);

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

        private void RefreshPaymentSnapshotAfterOrderCodeChange(
            Order order,
            SiteSettings? siteSettings)
        {
            if (order.PaymentMethod == PaymentMethods.CashOnDelivery)
                return;

            if (order.PaymentMethod == PaymentMethods.BankTransfer)
            {
                var payment = _vietQrPaymentService.CreatePendingPayment(
                    order,
                    siteSettings);
                if (!payment.Success || payment.Details == null)
                    throw new InvalidOperationException(payment.Message);
                order.PaymentDetails = payment.Details;
            }
            else if (order.PaymentDetails != null)
            {
                order.PaymentDetails.TransferContent = order.OrderCode;
            }

            if (order.PaymentHistory.Count > 0)
                order.PaymentHistory[^1].ChangedAtUtc =
                    order.PaymentDetails?.CreatedAtUtc ?? DateTime.UtcNow;
        }

        private async Task CompletePaymentSetupAfterSaveAsync(
            Order order,
            SiteSettings? siteSettings)
        {
            if (siteSettings == null)
                throw new InvalidOperationException(
                    "Payment configuration is unavailable.");

            order.PaymentDetails = order.PaymentMethod switch
            {
                PaymentMethods.BankTransfer =>
                    await _vietQrPaymentService.GenerateQrAfterOrderSavedAsync(order, siteSettings),
                PaymentMethods.MoMo =>
                    _moMoPaymentService.CreatePersonalQrPayment(order, siteSettings),
                PaymentMethods.ZaloPay =>
                    _zaloPayPaymentService.CreatePersonalQrPayment(order, siteSettings),
                _ => throw new InvalidOperationException(
                    "Unsupported payment method for payment setup.")
            };

            var update = await _orders.UpdateOneAsync(
                Builders<Order>.Filter.And(
                    Builders<Order>.Filter.Eq(existing => existing.Id, order.Id),
                    Builders<Order>.Filter.Eq(
                        existing => existing.PaymentStatus,
                        PaymentStatuses.Pending),
                    Builders<Order>.Filter.Ne(existing => existing.Status, "Đã hủy")),
                Builders<Order>.Update
                    .Set(existing => existing.PaymentDetails, order.PaymentDetails));

            if (update.MatchedCount != 1)
            {
                throw new InvalidOperationException(
                    "The saved order is no longer eligible for payment setup.");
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
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            Span<char> code = stackalloc char[13];
            code[0] = 'N';
            code[1] = 'B';
            for (var index = 2; index < code.Length; index++)
                code[index] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
            return new string(code);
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

            if (order.PaymentStatus != PaymentStatuses.Unpaid &&
                order.PaymentStatus != PaymentStatuses.Pending &&
                order.PaymentStatus != PaymentStatuses.Expired)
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

            var updates = new List<UpdateDefinition<Order>>
            {
                Builders<Order>.Update
                .Set(x => x.Status, "Đã hủy")
                .Set(x => x.UpdatedAt, now)
                .Push(x => x.StatusHistory, history)
            };
            var markOnlinePaymentFailed =
                order.PaymentMethod != PaymentMethods.CashOnDelivery &&
                order.PaymentStatus != PaymentStatuses.Paid;
            if (markOnlinePaymentFailed)
            {
                updates.Add(Builders<Order>.Update
                    .Set(x => x.PaymentStatus, PaymentStatuses.Failed)
                    .Push(x => x.PaymentHistory, new PaymentStatusHistoryEntry
                    {
                        Status = PaymentStatuses.Failed,
                        ChangedAtUtc = now,
                        ChangedBy = "Khách hàng",
                        Note = "Khách hàng đã hủy đơn trước khi hoàn tất thanh toán."
                    }));
            }
            var update = Builders<Order>.Update.Combine(updates);

            var unpaidFilter = Builders<Order>.Filter.Or(
                Builders<Order>.Filter.Eq(
                    x => x.PaymentStatus,
                    "Chưa thanh toán"),
                Builders<Order>.Filter.Exists("paymentStatus", false),
                Builders<Order>.Filter.Eq(x => x.PaymentStatus, string.Empty));
            unpaidFilter |= Builders<Order>.Filter.Eq(
                x => x.PaymentStatus,
                PaymentStatuses.Pending);
            unpaidFilter |= Builders<Order>.Filter.Eq(
                x => x.PaymentStatus,
                PaymentStatuses.Expired);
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
            if (markOnlinePaymentFailed)
            {
                order.PaymentStatus = PaymentStatuses.Failed;
                order.PaymentHistory ??= new List<PaymentStatusHistoryEntry>();
                order.PaymentHistory.Add(new PaymentStatusHistoryEntry
                {
                    Status = PaymentStatuses.Failed,
                    ChangedAtUtc = now,
                    ChangedBy = "Khách hàng",
                    Note = "Khách hàng đã hủy đơn trước khi hoàn tất thanh toán."
                });
            }
            order.StatusHistory ??= new List<OrderStatusHistory>();
            order.StatusHistory.Add(history);

            try
            {
                await _membershipService.RecalculateUserAsync(
                    userId,
                    "Đơn hàng bị hủy",
                    order.Id,
                    invalidatedOrder: true);
            }
            catch (Exception membershipException)
            {
                _logger.LogError(
                    membershipException,
                    "Đơn hàng {OrderCode} đã hủy nhưng không thể đồng bộ hạng thành viên {UserId}.",
                    order.OrderCode,
                    userId);
            }

            var voucherReleaseFailed = false;
            if (!string.IsNullOrWhiteSpace(order.VoucherId))
            {
                try
                {
                    if (!await _voucherService.ReleaseRedemptionAsync(
                            order.VoucherId,
                            order.Id!))
                    {
                        voucherReleaseFailed = true;
                        _logger.LogError(
                            "Không thể hoàn lượt voucher cho đơn hàng {OrderCode}, voucher {VoucherId}.",
                            order.OrderCode,
                            order.VoucherId);
                    }
                    else
                    {
                        try
                        {
                            await _customerVoucherService.MarkUnredeemedAsync(
                                userId,
                                order.VoucherId,
                                order.CreatedAt);
                        }
                        catch (Exception walletException)
                        {
                            _logger.LogError(
                                walletException,
                                "Đã hoàn lượt voucher cho đơn hàng {OrderCode} nhưng không thể cập nhật ví của {UserId}.",
                                order.OrderCode,
                                userId);
                        }
                    }
                }
                catch (Exception voucherException)
                {
                    voucherReleaseFailed = true;
                    _logger.LogError(
                        voucherException,
                        "Không thể hoàn lượt voucher cho đơn hàng {OrderCode}, voucher {VoucherId}.",
                        order.OrderCode,
                        order.VoucherId);
                }
            }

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
                    voucherReleaseFailed
                        ? "Đơn hàng đã hủy nhưng cần kiểm tra việc hoàn lượt voucher và tồn kho."
                        : _localizer["Order.Error.CancelledStockReview"].Value,
                    order);
            }

            if (voucherReleaseFailed)
            {
                return (
                    true,
                    "Đơn hàng đã hủy nhưng chưa thể hoàn lượt voucher. Vui lòng liên hệ hỗ trợ.",
                    order);
            }

            return (true, _localizer["Order.Success.Cancelled"], order);
        }
    }
}
