using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels;

public sealed class VoucherLineItem
{
    public string BookId { get; set; } = string.Empty;
    public string CategoryId { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}

public sealed record VoucherApplicationResult(
    bool Success,
    string Message,
    Voucher? Voucher,
    decimal EligibleSubtotal,
    decimal DiscountAmount)
{
    public static VoucherApplicationResult Failure(string message) =>
        new(false, message, null, 0, 0);
}

public sealed class VoucherCatalogViewModel
{
    public string? CurrentUserId { get; set; }
    public DateTime ServerNowUtc { get; set; }
    public bool IsAuthenticated { get; set; }
    public List<VoucherCatalogSectionViewModel> Sections { get; set; } = new();
}

public sealed class VoucherCatalogSectionViewModel
{
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Icon { get; set; } = "bi-ticket-perforated";
    public bool IsExpired { get; set; }
    public List<Voucher> Vouchers { get; set; } = new();
}

public sealed class VoucherApplyResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? VoucherCode { get; set; }
    public decimal Subtotal { get; set; }
    public decimal ShippingFee { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
}
