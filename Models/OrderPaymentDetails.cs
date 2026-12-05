using MongoDB.Bson.Serialization.Attributes;

namespace NAU_BOOKS.Web.Models;

public sealed class OrderPaymentDetails
{
    [BsonElement("provider")]
    public string Provider { get; set; } = string.Empty;

    [BsonElement("amount")]
    public decimal Amount { get; set; }

    [BsonElement("currency")]
    public string Currency { get; set; } = "VND";

    [BsonElement("bankName")]
    public string? BankName { get; set; }

    [BsonElement("bankBin")]
    public string? BankBin { get; set; }

    [BsonElement("bankCode")]
    public string? BankCode { get; set; }

    [BsonElement("bankAccountNumber")]
    public string? BankAccountNumber { get; set; }

    [BsonElement("bankAccountName")]
    public string? BankAccountName { get; set; }

    [BsonElement("transferContent")]
    public string? TransferContent { get; set; }

    [BsonElement("qrImageUrl")]
    public string? QrImageUrl { get; set; }

    [BsonElement("qrCode")]
    public string? QrCode { get; set; }

    [BsonElement("qrLink")]
    public string? QrLink { get; set; }

    [BsonElement("qrGenerationMode")]
    public string? QrGenerationMode { get; set; }

    [BsonElement("setupMessage")]
    public string? SetupMessage { get; set; }

    [BsonElement("gatewayTransactionId")]
    public string? GatewayTransactionId { get; set; }

    [BsonElement("transactionRefId")]
    public string? TransactionRefId { get; set; }

    [BsonElement("gatewayPaymentUrl")]
    public string? GatewayPaymentUrl { get; set; }

    [BsonElement("createdAtUtc")]
    public DateTime CreatedAtUtc { get; set; }

    [BsonElement("expiresAtUtc")]
    public DateTime ExpiresAtUtc { get; set; }

    [BsonElement("paidAtUtc")]
    public DateTime? PaidAtUtc { get; set; }

    [BsonElement("confirmedByUserId")]
    public string? ConfirmedByUserId { get; set; }

    [BsonElement("confirmedByName")]
    public string? ConfirmedByName { get; set; }

    [BsonElement("confirmedAtUtc")]
    public DateTime? ConfirmedAtUtc { get; set; }

    [BsonElement("bankTransactionReference")]
    public string? BankTransactionReference { get; set; }

    [BsonElement("confirmationNote")]
    public string? ConfirmationNote { get; set; }
}

public sealed class PaymentStatusHistoryEntry
{
    [BsonElement("status")]
    public string Status { get; set; } = string.Empty;

    [BsonElement("changedAtUtc")]
    public DateTime ChangedAtUtc { get; set; }

    [BsonElement("changedBy")]
    public string ChangedBy { get; set; } = string.Empty;

    [BsonElement("note")]
    public string Note { get; set; } = string.Empty;
}
