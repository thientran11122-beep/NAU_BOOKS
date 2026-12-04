using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Services;

public sealed class ChristmasService
{
    private const string CollectionName = "christmas_campaigns";
    private readonly IMongoCollection<ChristmasCampaign> _campaigns;
    private readonly BookService _bookService;

    public ChristmasService(
        MongoDbService mongoDbService,
        BookService bookService)
    {
        _campaigns = mongoDbService.Database
            .GetCollection<ChristmasCampaign>(CollectionName);
        _bookService = bookService;
    }

    public Task<List<ChristmasCampaign>> GetAllAsync() => _campaigns
        .Find(FilterDefinition<ChristmasCampaign>.Empty)
        .SortBy(campaign => campaign.SortOrder)
        .ThenByDescending(campaign => campaign.StartsAtUtc)
        .ToListAsync();

    public async Task<ChristmasCampaign?> GetByIdAsync(string id)
    {
        if (!ObjectId.TryParse(id, out _))
            return null;

        return await _campaigns
            .Find(campaign => campaign.Id == id)
            .FirstOrDefaultAsync();
    }

    public async Task<ChristmasCampaign?> GetCurrentAsync(DateTime utcNow)
    {
        utcNow = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var campaign = await _campaigns
            .Find(campaign =>
                campaign.IsActive &&
                campaign.StartsAtUtc <= utcNow &&
                campaign.EndsAtUtc >= utcNow)
            .SortBy(campaign => campaign.SortOrder)
            .ThenByDescending(campaign => campaign.StartsAtUtc)
            .FirstOrDefaultAsync();
        return campaign;
    }

    public async Task<ChristmasHomeViewModel?> GetHomeCampaignAsync(DateTime utcNow)
    {
        var campaign = await GetCurrentAsync(utcNow);
        return campaign == null
            ? null
            : await BuildHomeViewModelAsync(campaign);
    }

    public async Task<ChristmasHomeViewModel?> BuildHomeViewModelAsync(
        ChristmasCampaign campaign,
        bool isPreview = false)
    {
        var categories = campaign.Categories
            .Where(category =>
                category.IsActive &&
                !string.IsNullOrWhiteSpace(category.Id) &&
                !string.IsNullOrWhiteSpace(category.Name))
            .OrderBy(category => category.SortOrder)
            .Select(category => new ChristmasCategoryViewModel
            {
                Id = category.Id,
                Name = category.Name,
                ImageUrl = category.ImageUrl,
                BookCategoryId = category.BookCategoryId
            })
            .ToList();
        var categoryNames = categories.ToDictionary(
            category => category.Id,
            category => category.Name,
            StringComparer.Ordinal);

        var references = campaign.Products
            .Where(product => MongoDB.Bson.ObjectId.TryParse(product.BookId, out _))
            .GroupBy(product => product.BookId, StringComparer.Ordinal)
            .Select(group => group
                .OrderByDescending(product => product.IsFeatured)
                .ThenBy(product => product.SortOrder)
                .First())
            .ToList();
        var books = await _bookService.GetByIdsAsync(
            references.Select(product => product.BookId));
        var booksById = books
            .Where(book =>
                book.Id != null &&
                book.IsActive &&
                !string.IsNullOrWhiteSpace(book.Title) &&
                book.Price > 0)
            .ToDictionary(book => book.Id!, StringComparer.Ordinal);

        var products = references
            .Where(product => booksById.ContainsKey(product.BookId))
            .Select(reference =>
            {
                var book = booksById[reference.BookId];
                var categoryId = reference.ChristmasCategoryId is string requestedId &&
                                 categoryNames.ContainsKey(requestedId)
                    ? requestedId
                    : null;

                return new
                {
                    Reference = reference,
                    Product = new ChristmasProductViewModel
                    {
                        Book = book,
                        Price = book.Price,
                        CompareAtPrice = book.OriginalPrice > book.Price
                            ? book.OriginalPrice
                            : null,
                        ChristmasCategoryId = categoryId,
                        ChristmasCategoryName = categoryId != null
                            ? categoryNames[categoryId]
                            : null,
                        IsFeatured = reference.IsFeatured
                    }
                };
            })
            .OrderByDescending(item => item.Reference.IsFeatured)
            .ThenBy(item => item.Reference.SortOrder)
            .ThenByDescending(item => item.Product.Book.Sold)
            .Select(item => item.Product)
            .ToList();

        if (campaign.ProductDisplayLimit is > 0)
            products = products.Take(campaign.ProductDisplayLimit.Value).ToList();

        var hasCampaignContent =
            campaign.HeroBanners.Any() ||
            !string.IsNullOrWhiteSpace(campaign.DecorationImageUrl) ||
            !string.IsNullOrWhiteSpace(campaign.PromotionBannerUrl) ||
            categories.Count > 0 ||
            products.Count > 0;
        if (!hasCampaignContent)
            return null;

        return new ChristmasHomeViewModel
        {
            CampaignId = campaign.Id ?? string.Empty,
            Name = campaign.Name,
            DisplayTitle = campaign.DisplayTitle,
            ShortDescription = campaign.ShortDescription,
            HeroBanners = campaign.HeroBanners,
            DecorationImageUrl = campaign.DecorationImageUrl,
            PromotionBannerUrl = campaign.PromotionBannerUrl,
            Categories = categories,
            Products = products,
            IsPreview = isPreview
        };
    }

    public async Task CreateAsync(ChristmasCampaign campaign)
    {
        var now = DateTime.UtcNow;
        campaign.Id = null;
        campaign.CreatedAt = now;
        campaign.UpdatedAt = now;
        await _campaigns.InsertOneAsync(campaign);
    }

    public async Task<bool> UpdateAsync(
        string id,
        DateTime expectedUpdatedAtUtc,
        ChristmasCampaign campaign)
    {
        if (!ObjectId.TryParse(id, out _))
            return false;

        campaign.Id = id;
        campaign.UpdatedAt = DateTime.UtcNow;
        var update = Builders<ChristmasCampaign>.Update
            .Set(item => item.Name, campaign.Name)
            .Set(item => item.DisplayTitle, campaign.DisplayTitle)
            .Set(item => item.ShortDescription, campaign.ShortDescription)
            .Set(item => item.HeroBanners, campaign.HeroBanners)
            .Set(item => item.DecorationImageUrl, campaign.DecorationImageUrl)
            .Set(item => item.PromotionBannerUrl, campaign.PromotionBannerUrl)
            .Set(item => item.StartsAtUtc, campaign.StartsAtUtc)
            .Set(item => item.EndsAtUtc, campaign.EndsAtUtc)
            .Set(item => item.IsActive, campaign.IsActive)
            .Set(item => item.SortOrder, campaign.SortOrder)
            .Set(item => item.ProductDisplayLimit, campaign.ProductDisplayLimit)
            .Set(item => item.Categories, campaign.Categories)
            .Set(item => item.Products, campaign.Products)
            .Set(item => item.UpdatedAt, campaign.UpdatedAt);
        var result = await _campaigns.UpdateOneAsync(
            item => item.Id == id &&
                    item.UpdatedAt == expectedUpdatedAtUtc,
            update);
        return result.MatchedCount > 0;
    }

    public async Task<bool> SetActiveAsync(string id, bool isActive)
    {
        if (!ObjectId.TryParse(id, out _))
            return false;

        var result = await _campaigns.UpdateOneAsync(
            campaign => campaign.Id == id,
            Builders<ChristmasCampaign>.Update
                .Set(campaign => campaign.IsActive, isActive)
                .Set(campaign => campaign.UpdatedAt, DateTime.UtcNow));
        return result.MatchedCount > 0;
    }

    public async Task<bool> DeleteAsync(string id)
    {
        if (!ObjectId.TryParse(id, out _))
            return false;

        var result = await _campaigns.DeleteOneAsync(
            campaign => campaign.Id == id);
        return result.DeletedCount > 0;
    }
}
