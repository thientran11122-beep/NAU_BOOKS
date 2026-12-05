using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels;

public sealed class AdminPaymentRowViewModel
{
    public Order Order { get; set; } = new();
    public string Status { get; set; } = PaymentStatuses.Unpaid;
}

public sealed class AdminPaymentsViewModel
{
    public List<AdminPaymentRowViewModel> Payments { get; set; } = new();
    public string? Keyword { get; set; }
    public string? PaymentMethod { get; set; }
    public string? PaymentStatus { get; set; }
    public int TotalCount { get; set; }
    public int PendingCount { get; set; }
    public int PaidCount { get; set; }
    public decimal PaidAmount { get; set; }
}
