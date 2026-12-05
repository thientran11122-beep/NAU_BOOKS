using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels
{
    public class HomePageViewModel
    {
        public IReadOnlyList<Category> Categories { get; set; } = Array.Empty<Category>();
        public IReadOnlyList<Book> BestSellers { get; set; } = Array.Empty<Book>();
        public BestSellerSectionViewModel BestSellerSection { get; set; } = new();
        public IReadOnlyList<Book> NewBooks { get; set; } = Array.Empty<Book>();
        public IReadOnlyList<Book> FeaturedBooks { get; set; } = Array.Empty<Book>();
        public IReadOnlyList<Banner> HeroBanners { get; set; } = Array.Empty<Banner>();
        public IReadOnlyList<Banner> PromoBanners { get; set; } = Array.Empty<Banner>();
        public IReadOnlyList<Banner> MiddleBanners { get; set; } = Array.Empty<Banner>();
        public IReadOnlyList<Banner> FooterBanners { get; set; } = Array.Empty<Banner>();
        public FlashSaleCampaignViewModel? FlashSaleCampaign { get; set; }
        public ChristmasHomeViewModel? ChristmasCampaign { get; set; }
        public string ChristmasEventSlug { get; set; } = "Christmas";
        public string? PromotionEventSlug { get; set; }
        public HashSet<string> PromotionEventBannerIds { get; set; } =
            new(StringComparer.Ordinal);
    }
}
