using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Http;
using NAU_BOOKS.Web.Models;
using QRCoder;

namespace NAU_BOOKS.Web.Services;

public sealed class VietQrPaymentService
{
    private const string GenerateQrEndpoint =
        "https://api.vietqr.org/vqr/api/qr/generate-customer";
    private const int MaximumQrImageBytes = 5 * 1024 * 1024;
    private static readonly Regex BankCodePattern =
        new(@"^[A-Za-z0-9]{2,10}$", RegexOptions.Compiled);
    private static readonly Regex BankBinPattern =
        new(@"^\d{6}$", RegexOptions.Compiled);
    private static readonly Regex AccountPattern =
        new(@"^[A-Za-z0-9-]{5,30}$", RegexOptions.Compiled);
    private static readonly Regex OrderCodePattern =
        new(@"^[A-Z0-9]{1,13}$", RegexOptions.Compiled);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<VietQrPaymentService> _logger;

    public VietQrPaymentService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<VietQrPaymentService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public bool IsApiConfigured =>
        !string.IsNullOrWhiteSpace(_configuration["Payments:VietQr:BearerToken"]);

    public bool IsConfigured(SiteSettings? settings) =>
        settings?.BankTransferEnabled == true &&
        !string.IsNullOrWhiteSpace(settings.BankName) &&
        BankCodePattern.IsMatch(settings.BankCode ?? string.Empty) &&
        BankBinPattern.IsMatch(settings.BankBin ?? string.Empty) &&
        AccountPattern.IsMatch(settings.BankAccountNumber ?? string.Empty) &&
        !string.IsNullOrWhiteSpace(settings.BankAccountName);

    public (bool Success, OrderPaymentDetails? Details, string Message)
        CreatePendingPayment(Order order, SiteSettings? settings)
    {
        if (!IsConfigured(settings))
        {
            return (
                false,
                null,
                "Thanh toán VietQR chưa được cấu hình đầy đủ. Vui lòng chọn phương thức khác.");
        }

        if (order.TotalAmount <= 0 ||
            decimal.Truncate(order.TotalAmount) != order.TotalAmount)
        {
            return (
                false,
                null,
                "Tổng tiền phải là số nguyên VND để tạo mã VietQR chính xác.");
        }

        if (!OrderCodePattern.IsMatch(order.OrderCode))
        {
            return (
                false,
                null,
                "Mã đơn hàng không phù hợp giới hạn của VietQR. Vui lòng thử lại.");
        }

        var now = DateTime.UtcNow;
        return (
            true,
            new OrderPaymentDetails
            {
                Provider = "VietQR",
                Amount = order.TotalAmount,
                Currency = "VND",
                BankName = settings!.BankName.Trim(),
                BankCode = settings.BankCode.Trim(),
                BankBin = settings.BankBin.Trim(),
                BankAccountNumber = settings.BankAccountNumber.Trim(),
                BankAccountName = settings.BankAccountName.Trim(),
                TransferContent = order.OrderCode,
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddHours(24),
                QrGenerationMode = settings.VietQrUseOfficialApi
                    ? "VietQrApi"
                    : "VietQrFallback"
            },
            string.Empty);
    }

    public async Task<OrderPaymentDetails> GenerateQrAfterOrderSavedAsync(
        Order order,
        SiteSettings settings,
        CancellationToken cancellationToken = default)
    {
        var payment = order.PaymentDetails
            ?? throw new InvalidOperationException("VietQR payment details are missing.");
        if (payment.Provider != "VietQR" ||
            payment.Amount != order.TotalAmount ||
            payment.TransferContent != order.OrderCode)
        {
            throw new InvalidOperationException(
                "VietQR payment snapshot does not match the saved order.");
        }

        if (settings.VietQrUseOfficialApi && IsApiConfigured)
        {
            try
            {
                await GenerateOfficialQrAsync(
                    order,
                    payment,
                    cancellationToken);
                payment.QrGenerationMode = "VietQrApi";
                payment.SetupMessage =
                    "Mã QR được tạo bởi VietQR API. Thanh toán vẫn cần Admin đối soát thủ công.";
                return payment;
            }
            catch (Exception ex) when (
                ex is HttpRequestException ||
                ex is JsonException ||
                ex is InvalidDataException ||
                ex is TaskCanceledException)
            {
                _logger.LogWarning(
                    ex,
                    "Không thể tạo QR qua VietQR API cho đơn hàng {OrderCode}; dùng QR dự phòng.",
                    order.OrderCode);
                payment.SetupMessage =
                    "VietQR API không khả dụng; đang dùng QR dự phòng. Giao dịch vẫn cần Admin xác nhận thủ công.";
            }
        }
        else if (settings.VietQrUseOfficialApi)
        {
            payment.SetupMessage =
                "Chưa cấu hình VietQR API Bearer Token; đang dùng QR dự phòng. Giao dịch cần Admin xác nhận thủ công.";
        }
        else
        {
            payment.SetupMessage =
                "Đang dùng QR chuyển khoản dự phòng; giao dịch cần Admin xác nhận thủ công.";
        }

        payment.QrGenerationMode = "VietQrFallback";
        payment.QrImageUrl = BuildFallbackQrImageUrl(payment);
        return payment;
    }

    public async Task<byte[]> DownloadQrImageAsync(
        OrderPaymentDetails payment,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(payment.QrCode))
        {
            return PngByteQRCodeHelper.GetQRCode(
                payment.QrCode,
                QRCodeGenerator.ECCLevel.M,
                10);
        }

        var imageUrl = payment.QrImageUrl;
        if (string.IsNullOrWhiteSpace(imageUrl) &&
            payment.Provider == "VietQR")
        {
            imageUrl = BuildFallbackQrImageUrl(payment);
        }

        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var imageUri) ||
            imageUri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(
                imageUri.Host,
                "img.vietqr.io",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("VietQR image URL is invalid.");
        }

        using var client = _httpClientFactory.CreateClient(nameof(VietQrPaymentService));
        using var response = await client.GetAsync(
            imageUri,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        if (!string.Equals(
                response.Content.Headers.ContentType?.MediaType,
                "image/png",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("VietQR did not return a PNG image.");
        }

        if (response.Content.Headers.ContentLength is > MaximumQrImageBytes)
            throw new InvalidDataException("VietQR image exceeds the allowed size.");

        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int bytesRead;
        while ((bytesRead = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (output.Length + bytesRead > MaximumQrImageBytes)
                throw new InvalidDataException("VietQR image exceeds the allowed size.");

            await output.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
        }

        var image = output.ToArray();
        if (image.Length < 8 ||
            !image.AsSpan(0, 8).SequenceEqual(
                new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            throw new InvalidDataException("VietQR returned an invalid PNG image.");
        }

        return image;
    }

    public string BuildFallbackQrImageUrl(OrderPaymentDetails payment)
    {
        if (!BankBinPattern.IsMatch(payment.BankBin ?? string.Empty) ||
            !AccountPattern.IsMatch(payment.BankAccountNumber ?? string.Empty) ||
            payment.Amount <= 0 ||
            decimal.Truncate(payment.Amount) != payment.Amount ||
            string.IsNullOrWhiteSpace(payment.TransferContent))
        {
            throw new InvalidOperationException(
                "VietQR fallback details are incomplete.");
        }

        var amount = payment.Amount.ToString("0", CultureInfo.InvariantCulture);
        return "https://img.vietqr.io/image/" +
               Uri.EscapeDataString(payment.BankBin!) +
               "-" +
               Uri.EscapeDataString(payment.BankAccountNumber!) +
               "-compact2.png?amount=" +
               amount +
               "&addInfo=" +
               Uri.EscapeDataString(payment.TransferContent!) +
               "&accountName=" +
               Uri.EscapeDataString(payment.BankAccountName ?? string.Empty);
    }

    private async Task GenerateOfficialQrAsync(
        Order order,
        OrderPaymentDetails payment,
        CancellationToken cancellationToken)
    {
        var token = _configuration["Payments:VietQr:BearerToken"]?.Trim();
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("VietQR API Bearer Token is not configured.");

        var requestBody = new GenerateCustomerQrRequest
        {
            BankCode = payment.BankCode!,
            BankAccount = payment.BankAccountNumber!,
            UserBankName = payment.BankAccountName!,
            Content = payment.TransferContent!,
            QrType = 0,
            Amount = decimal.ToInt64(payment.Amount),
            OrderId = order.OrderCode,
            TransType = "C"
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            GenerateQrEndpoint);
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(requestBody);

        using var client = _httpClientFactory.CreateClient(nameof(VietQrPaymentService));
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"VietQR returned HTTP {(int)response.StatusCode}.");
        }

        var result = await response.Content.ReadFromJsonAsync<VietQrGenerateCustomerResponse>(
            cancellationToken: cancellationToken);
        if (result == null ||
            string.IsNullOrWhiteSpace(result.QrCode) ||
            result.QrCode.Length > 8000 ||
            result.OrderId != order.OrderCode ||
            result.BankAccount != payment.BankAccountNumber ||
            !string.Equals(result.BankCode, payment.BankCode, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(result.UserBankName, payment.BankAccountName, StringComparison.OrdinalIgnoreCase) ||
            result.Content != payment.TransferContent ||
            !TryParseResponseAmount(result.Amount, out var amount) ||
            amount != decimal.ToInt64(payment.Amount))
        {
            throw new InvalidDataException(
                "VietQR response does not match the requested payment snapshot.");
        }

        if (!string.IsNullOrWhiteSpace(result.QrLink) &&
            (!Uri.TryCreate(result.QrLink, UriKind.Absolute, out var qrLink) ||
             qrLink.Scheme != Uri.UriSchemeHttps ||
             !string.Equals(
                 qrLink.Host,
                 "pro.vietqr.vn",
                 StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("VietQR returned an untrusted QR link.");
        }

        payment.QrCode = result.QrCode;
        payment.QrLink = result.QrLink;
        payment.GatewayTransactionId = result.TransactionId;
        payment.TransactionRefId = result.TransactionRefId;
        payment.QrImageUrl = null;
    }

    private static bool TryParseResponseAmount(JsonElement value, out long amount)
    {
        amount = 0;
        if (value.ValueKind == JsonValueKind.String)
        {
            return long.TryParse(
                value.GetString(),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out amount);
        }

        return value.ValueKind == JsonValueKind.Number &&
               value.TryGetInt64(out amount);
    }

    private sealed class GenerateCustomerQrRequest
    {
        [JsonPropertyName("bankCode")]
        public string BankCode { get; set; } = string.Empty;

        [JsonPropertyName("bankAccount")]
        public string BankAccount { get; set; } = string.Empty;

        [JsonPropertyName("userBankName")]
        public string UserBankName { get; set; } = string.Empty;

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;

        [JsonPropertyName("qrType")]
        public int QrType { get; set; }

        [JsonPropertyName("amount")]
        public long Amount { get; set; }

        [JsonPropertyName("orderId")]
        public string OrderId { get; set; } = string.Empty;

        [JsonPropertyName("transType")]
        public string TransType { get; set; } = string.Empty;
    }

    private sealed class VietQrGenerateCustomerResponse
    {
        [JsonPropertyName("bankCode")]
        public string? BankCode { get; set; }

        [JsonPropertyName("bankAccount")]
        public string? BankAccount { get; set; }

        [JsonPropertyName("userBankName")]
        public string? UserBankName { get; set; }

        [JsonPropertyName("amount")]
        public JsonElement Amount { get; set; }

        [JsonPropertyName("content")]
        public string? Content { get; set; }

        [JsonPropertyName("qrCode")]
        public string? QrCode { get; set; }

        [JsonPropertyName("qrLink")]
        public string? QrLink { get; set; }

        [JsonPropertyName("transactionId")]
        public string? TransactionId { get; set; }

        [JsonPropertyName("transactionRefId")]
        public string? TransactionRefId { get; set; }

        [JsonPropertyName("orderId")]
        public string? OrderId { get; set; }
    }
}
