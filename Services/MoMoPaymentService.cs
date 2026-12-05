using Microsoft.Extensions.Configuration;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services;

public sealed class MoMoPaymentService
{
    private readonly IConfiguration _configuration;

    public MoMoPaymentService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public bool HasMerchantCredentials =>
        HasValue("Payments:MoMo:PartnerCode") &&
        HasValue("Payments:MoMo:AccessKey") &&
        HasValue("Payments:MoMo:SecretKey") &&
        HasValue("Payments:MoMo:Endpoint") &&
        HasValue("Payments:MoMo:ReturnUrl") &&
        HasValue("Payments:MoMo:NotifyUrl");

    public bool CanAcceptPayments => false;

    public string AvailabilityMessage => HasMerchantCredentials
        ? "Đã có thông tin Merchant nhưng tích hợp API chưa được kích hoạt."
        : "Chưa cấu hình MoMo Merchant; có thể dùng QR cá nhân do Admin tải lên.";

    public bool IsPersonalQrAvailable(SiteSettings? settings) =>
        settings?.MoMoEnabled == true &&
        !string.IsNullOrWhiteSpace(settings.MoMoRecipientName) &&
        IsManagedQrPath(settings.MoMoQrImageUrl);

    public OrderPaymentDetails CreatePersonalQrPayment(
        Order order,
        SiteSettings settings)
    {
        if (!IsPersonalQrAvailable(settings))
            throw new InvalidOperationException("MoMo QR cá nhân chưa được cấu hình.");

        var existingPayment = order.PaymentDetails;
        var now = existingPayment?.CreatedAtUtc ?? DateTime.UtcNow;
        return new OrderPaymentDetails
        {
            Provider = "MoMoPersonalQr",
            Amount = order.TotalAmount,
            Currency = "VND",
            BankAccountName = settings.MoMoRecipientName.Trim(),
            TransferContent = order.OrderCode,
            QrImageUrl = settings.MoMoQrImageUrl,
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
