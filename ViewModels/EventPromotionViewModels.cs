using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.ViewModels;

public sealed class EventPromotionPageViewModel
{
    public Event Event { get; set; } = new();

    public IReadOnlyList<EventPromotionProductViewModel> Products { get; set; } =
        Array.Empty<EventPromotionProductViewModel>();

    public IReadOnlyList<Voucher> Vouchers { get; set; } = Array.Empty<Voucher>();

    public IReadOnlyList<BestSellerBookViewModel> BestSellerBooks { get; set; } =
        Array.Empty<BestSellerBookViewModel>();

    public bool IsUpcoming { get; set; }

    public bool IsLive { get; set; }

    public bool IsEnded { get; set; }

    public bool HasActiveWheel { get; set; }

    public bool Is1212Event =>
        string.Equals(Event.Slug, "12-12", StringComparison.OrdinalIgnoreCase);

    public string CountdownTargetUtc { get; set; } = string.Empty;

    public string StartDateLocal { get; set; } = string.Empty;

    public string EndDateLocal { get; set; } = string.Empty;

    public string? RegistrationUrl { get; set; }
}

public sealed class EventPromotionProductViewModel
{
    public Book Book { get; set; } = new();

    public FlashSaleOffer Offer { get; set; } = null!;
}
