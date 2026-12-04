namespace NAU_BOOKS.Web.ViewModels;

public sealed class FlashSaleCampaignViewModel
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public DateTime ServerNowUtc { get; set; }
    public bool IsLive { get; set; }
    public int SortOrder { get; set; }
    public List<FlashSaleProductViewModel> Products { get; set; } = new();
}

public sealed class FlashSaleProductViewModel
{
    public string FlashSaleId { get; set; } = string.Empty;
    public string CampaignName { get; set; } = string.Empty;
    public string BookId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string ImageUrl { get; set; } = string.Empty;
    public string ISBN { get; set; } = string.Empty;
    public decimal RegularPrice { get; set; }
    public decimal FlashPrice { get; set; }
    public int Stock { get; set; }
    public int? MaximumQuantity { get; set; }
    public int SoldQuantity { get; set; }
    public int SortOrder { get; set; }
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public bool IsLive { get; set; }

    public int? RemainingQuantity => MaximumQuantity.HasValue
        ? Math.Max(0, MaximumQuantity.Value - SoldQuantity)
        : null;

    public int DiscountPercentage => RegularPrice <= 0
        ? 0
        : (int)Math.Round(
            (RegularPrice - FlashPrice) * 100m / RegularPrice,
            MidpointRounding.AwayFromZero);

    public int SoldPercentage => MaximumQuantity is > 0
        ? Math.Clamp((int)Math.Round(
            (decimal)SoldQuantity * 100 / MaximumQuantity.Value,
            MidpointRounding.AwayFromZero), 0, 100)
        : 0;
}

public sealed class FlashSalePublicPageViewModel
{
    public string Search { get; set; } = string.Empty;
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalItems { get; set; }
    public DateTime ServerNowUtc { get; set; }
    public IReadOnlyList<FlashSaleProductViewModel> Products { get; set; } =
        Array.Empty<FlashSaleProductViewModel>();
    public FlashSaleCampaignViewModel? TimerCampaign { get; set; }

    public int TotalPages => Math.Max(
        1,
        (int)Math.Ceiling((double)TotalItems / PageSize));
}
