using Microsoft.Extensions.Configuration;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services;

public sealed class ZaloPayPaymentService
{
    private readonly IConfiguration _configuration;

    public ZaloPayPaymentService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public bool HasMerchantCredentials =>
        HasValue("Payments:ZaloPay:AppId") &&
        HasValue("Payments:ZaloPay:Key1") &&
        HasValue("Payments:ZaloPay:Key2") &&
        HasValue("Payments:ZaloPay:Endpoint") &&
        HasValue("Payments:ZaloPay:CallbackUrl");

    public bool CanAcceptPayments => false;

    public string AvailabilityMessage => HasMerchantCredentials
        ? "Đã có thông tin Merchant nhưng tích hợp API chưa được kích hoạt."
        : "Chưa cấu hình ZaloPay Merchant; có thể dùng QR cá nhân do Admin tải lên.";

    public bool IsPersonalQrAvailable(SiteSettings? settings) =>
        settings?.ZaloPayEnabled == true &&
        !string.IsNullOrWhiteSpace(settings.ZaloPayRecipientName) &&
        IsManagedQrPath(settings.ZaloPayQrImageUrl);

    public OrderPaymentDetails CreatePersonalQrPayment(
        Order order,
        SiteSettings settings)
    {
        if (!IsPersonalQrAvailable(settings))
            throw new InvalidOperationException("ZaloPay QR cá nhân chưa được cấu hình.");

        var existingPayment = order.PaymentDetails;
        var now = existingPayment?.CreatedAtUtc ?? DateTime.UtcNow;
        return new OrderPaymentDetails
        {
            Provider = "ZaloPayPersonalQr",
            Amount = order.TotalAmount,
            Currency = "VND",
            BankAccountName = settings.ZaloPayRecipientName.Trim(),
            TransferContent = order.OrderCode,
            QrImageUrl = settings.ZaloPayQrImageUrl,
            QrGenerationMode = "PersonalStaticQr",
            SetupMessage =
                "Đây là QR cá nhân tĩnh. Hãy tự nhập đúng số tiền và mã đơn; Admin cần xác nhận giao dịch.",
            CreatedAtUtc = now,
            ExpiresAtUtc = existingPayment?.ExpiresAtUtc ?? now.AddHours(24)
        };
    }

    private static bool IsManagedQrPath(string? imageUrl) =>
        !string.IsNullOrWhiteSpace(imageUrl) &&
        imageUrl.StartsWith(
            "/uploads/payment-methods/",
            StringComparison.Ordinal) &&
        !imageUrl.Contains("..", StringComparison.Ordinal);

    private bool HasValue(string key) =>
        !string.IsNullOrWhiteSpace(_configuration[key]);
}
