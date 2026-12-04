using System.ComponentModel.DataAnnotations;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels;

public sealed class BestSellerSectionViewModel
{
    public IReadOnlyList<Category> Categories { get; set; } = Array.Empty<Category>();
    public IReadOnlyList<BestSellerBookViewModel> Books { get; set; } =
        Array.Empty<BestSellerBookViewModel>();
    public string? SelectedCategoryId { get; set; }
    public bool HasCompletedSales { get; set; }
    public bool IsCuratedView { get; set; }
    public bool IsFeaturedFallback { get; set; }
    public int ProductDisplayLimit { get; set; } = 8;
    public int FeaturedBookCount { get; set; }
}

public sealed class BestSellerBookViewModel
{
    public Book Book { get; set; } = new();
    public long SoldCount { get; set; }
    public int Rank { get; set; }
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public bool IsAdminFeatured { get; set; }
    public int FeaturedOrder { get; set; }
}

public sealed class BestSellerAdminPageViewModel
{
    public IReadOnlyList<Category> Categories { get; set; } = Array.Empty<Category>();
    public IReadOnlyList<BestSellerBookViewModel> Rankings { get; set; } =
        Array.Empty<BestSellerBookViewModel>();
    public IReadOnlyList<BestSellerCandidateViewModel> FeatureCandidates { get; set; } =
        Array.Empty<BestSellerCandidateViewModel>();
    public string? CategoryId { get; set; }
    public string? Keyword { get; set; }
    public int ProductDisplayLimit { get; set; } = 8;
    public int FeaturedBookCount { get; set; }
    public bool HasCompletedSales { get; set; }
}

public sealed class BestSellerCandidateViewModel
{
    public Book Book { get; set; } = new();
    public bool IsFeatured { get; set; }
    public int SortOrder { get; set; }
}

public sealed class BestSellerConfigurationInputModel
{
    [Range(1, 24, ErrorMessage = "Số sách hiển thị phải từ 1 đến 24.")]
    public int ProductDisplayLimit { get; set; } = 8;

    public string? CategoryId { get; set; }
    public string? Keyword { get; set; }
    public List<BestSellerFeaturedBookInputModel> FeaturedBooks { get; set; } = new();
}

public sealed class BestSellerFeaturedBookInputModel
{
    public string BookId { get; set; } = string.Empty;
    public bool IsFeatured { get; set; }

    [Range(0, 10000, ErrorMessage = "Thứ tự ưu tiên phải từ 0 đến 10000.")]
    public int SortOrder { get; set; }
}
