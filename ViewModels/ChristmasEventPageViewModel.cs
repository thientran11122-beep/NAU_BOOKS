namespace NAU_BOOKS.Web.ViewModels;

public sealed class ChristmasEventPageViewModel
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string? Location { get; set; }
    public string? RegistrationUrl { get; set; }
    public string? HeroImageUrl { get; set; }
    public string? PromotionBannerUrl { get; set; }
    public string? CampaignDescription { get; set; }
    public string CountdownTargetUtc { get; set; } = string.Empty;
    public string? StartDateVietnam { get; set; }
    public string? EndDateVietnam { get; set; }
    public IReadOnlyList<string> GalleryImages { get; set; } = Array.Empty<string>();
    public IReadOnlyList<ChristmasEventCategoryViewModel> Categories { get; set; } =
        Array.Empty<ChristmasEventCategoryViewModel>();
    public IReadOnlyList<ChristmasEventProductViewModel> Products { get; set; } =
        Array.Empty<ChristmasEventProductViewModel>();
}

public sealed class ChristmasEventCategoryViewModel
{
    public string FilterId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    public string? BookCategoryId { get; set; }
}

public sealed class ChristmasEventProductViewModel
{
    public NAU_BOOKS.Web.Models.Book Book { get; set; } = new();
    public decimal Price { get; set; }
    public decimal? CompareAtPrice { get; set; }
    public string? CategoryFilterId { get; set; }
}
