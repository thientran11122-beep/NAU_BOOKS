using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels;

public sealed class ChristmasHomeViewModel
{
    public string CampaignId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string DisplayTitle { get; set; } = string.Empty;
    public string ShortDescription { get; set; } = string.Empty;
    public IReadOnlyList<string> HeroBanners { get; set; } = Array.Empty<string>();
    public string? DecorationImageUrl { get; set; }
    public string? PromotionBannerUrl { get; set; }
    public IReadOnlyList<ChristmasCategoryViewModel> Categories { get; set; } =
        Array.Empty<ChristmasCategoryViewModel>();
    public IReadOnlyList<ChristmasProductViewModel> Products { get; set; } =
        Array.Empty<ChristmasProductViewModel>();
    public bool IsPreview { get; set; }
}

public sealed class ChristmasCategoryViewModel
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    public string? BookCategoryId { get; set; }
}

public sealed class ChristmasProductViewModel
{
    public Book Book { get; set; } = new();
    public decimal Price { get; set; }
    public decimal? CompareAtPrice { get; set; }
    public string? ChristmasCategoryId { get; set; }
    public string? ChristmasCategoryName { get; set; }
    public bool IsFeatured { get; set; }
}
