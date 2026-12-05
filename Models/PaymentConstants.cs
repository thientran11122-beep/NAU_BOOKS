namespace NAU_BOOKS.Web.Models;

public static class PaymentMethods
{
    public const string CashOnDelivery = "COD";
    public const string BankTransfer = "BankTransfer";
    public const string ZaloPay = "ZaloPay";
    public const string MoMo = "MoMo";
}

public static class PaymentStatuses
{
    public const string Unpaid = "Chưa thanh toán";
    public const string Pending = "Chờ thanh toán";
    public const string Paid = "Đã thanh toán";
    public const string Failed = "Thanh toán thất bại";
    public const string Expired = "Đã hết hạn";
    public const string Refunded = "Đã hoàn tiền";
}
