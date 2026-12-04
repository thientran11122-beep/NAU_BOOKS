using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Services;

public sealed class FlashSaleService
{
    private readonly IMongoCollection<FlashSale> _flashSales;
    private readonly BookService _bookService;

    public FlashSaleService(
        MongoDbService mongoDbService,
        BookService bookService)
    {
        _flashSales = mongoDbService.Database
            .GetCollection<FlashSale>("flash_sales");
        _bookService = bookService;
    }

    public Task<List<FlashSale>> GetAllAsync() => _flashSales
        .Find(_ => true)
        .SortBy(sale => sale.SortOrder)
        .ThenByDescending(sale => sale.StartsAtUtc)
        .ToListAsync();

    public async Task<FlashSale?> GetByIdAsync(string id)
    {
        if (!ObjectId.TryParse(id, out _))
            return null;

        return await _flashSales
            .Find(sale => sale.Id == id)
            .FirstOrDefaultAsync();
    }

    public async Task CreateAsync(FlashSale sale)
    {
        sale.Id = null;
        sale.CreatedAt = DateTime.UtcNow;
        sale.UpdatedAt = sale.CreatedAt;
        await _flashSales.InsertOneAsync(sale);
    }

    public async Task<bool> UpdateAsync(
        string id,
        FlashSale sale,
        long expectedUpdatedAtTicks)
    {
        if (!ObjectId.TryParse(id, out _))
            return false;

        var existing = await GetByIdAsync(id);
        if (existing == null ||
            existing.UpdatedAt.Ticks != expectedUpdatedAtTicks)
            return false;

        sale.Id = id;
        sale.CreatedAt = existing.CreatedAt;
        sale.UpdatedAt = DateTime.UtcNow;
        PreserveSoldItems(existing, sale);

        var result = await _flashSales.ReplaceOneAsync(
            existingSale => existingSale.Id == id &&
                            existingSale.UpdatedAt == existing.UpdatedAt,
            sale);

        return result.MatchedCount > 0;
    }

    public async Task<bool> ToggleStatusAsync(string id)
    {
        var sale = await GetByIdAsync(id);
        if (sale == null)
            return false;

        var result = await _flashSales.UpdateOneAsync(
            current => current.Id == id &&
                       current.IsActive == sale.IsActive,
            Builders<FlashSale>.Update
                .Set(current => current.IsActive, !sale.IsActive)
                .Set(current => current.UpdatedAt, DateTime.UtcNow));

        return result.ModifiedCount > 0;
    }

    public async Task<bool> DeleteAsync(string id)
    {
        if (!ObjectId.TryParse(id, out _))
            return false;

        var result = await _flashSales.DeleteOneAsync(sale => sale.Id == id);
        return result.DeletedCount > 0;
    }

    public async Task<List<FlashSaleCampaignViewModel>> GetPublicCampaignsAsync(
        DateTime utcNow)
    {
        utcNow = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);

        var candidates = await _flashSales
            .Find(sale => sale.IsActive && sale.EndsAtUtc > utcNow)
            .SortBy(sale => sale.SortOrder)
            .ThenBy(sale => sale.StartsAtUtc)
            .ToListAsync();

        var activeSales = candidates
            .Where(sale => sale.StartsAtUtc <= utcNow)
            .ToList();

        if (activeSales.Count == 0)
        {
            var nextSale = candidates
                .Where(sale => sale.StartsAtUtc > utcNow)
                .OrderBy(sale => sale.StartsAtUtc)
                .ThenBy(sale => sale.SortOrder)
                .Take(1)
                .ToList();

            activeSales = nextSale;
        }

        if (activeSales.Count == 0)
            return new List<FlashSaleCampaignViewModel>();

        var bookIds = activeSales
            .SelectMany(sale => sale.Items)
            .Where(item => item.IsActive)
            .Select(item => item.BookId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var books = await _bookService.GetByIdsAsync(bookIds);
        var booksById = books
            .Where(book => book.Id != null)
            .ToDictionary(book => book.Id!, StringComparer.Ordinal);

        var campaigns = new List<FlashSaleCampaignViewModel>();
        foreach (var sale in activeSales)
        {
            if (sale.Id == null)
                continue;

            var campaign = new FlashSaleCampaignViewModel
            {
                Id = sale.Id,
                Name = sale.Name,
                StartsAtUtc = DateTime.SpecifyKind(
                    sale.StartsAtUtc,
                    DateTimeKind.Utc),
                EndsAtUtc = DateTime.SpecifyKind(
                    sale.EndsAtUtc,
                    DateTimeKind.Utc),
                ServerNowUtc = utcNow,
                IsLive = sale.StartsAtUtc <= utcNow &&
                         sale.EndsAtUtc > utcNow,
                SortOrder = sale.SortOrder
            };

            foreach (var item in sale.Items
                .Where(item => item.IsActive)
                .OrderBy(item => item.SortOrder))
            {
                if (!booksById.TryGetValue(item.BookId, out var book) ||
                    !book.IsActive ||
                    book.Stock <= 0 ||
                    item.FlashPrice <= 0 ||
                    item.FlashPrice >= book.Price)
                {
                    continue;
                }

                campaign.Products.Add(new FlashSaleProductViewModel
                {
                    FlashSaleId = sale.Id,
                    CampaignName = sale.Name,
                    BookId = book.Id!,
                    Title = book.Title,
                    Author = book.Author,
                    ImageUrl = book.ImageUrl,
                    ISBN = book.ISBN,
                    RegularPrice = book.Price,
                    FlashPrice = item.FlashPrice,
                    Stock = book.Stock,
                    MaximumQuantity = item.MaximumQuantity,
                    SoldQuantity = item.SoldQuantity,
                    SortOrder = item.SortOrder,
                    StartsAtUtc = campaign.StartsAtUtc,
                    EndsAtUtc = campaign.EndsAtUtc,
                    IsLive = campaign.IsLive
                });
            }

            if (campaign.Products.Count > 0)
                campaigns.Add(campaign);
        }

        return campaigns;
    }

    public async Task<FlashSaleCampaignViewModel?> GetHomeCampaignAsync(
        DateTime utcNow)
    {
        var campaigns = await GetPublicCampaignsAsync(utcNow);
        var currentOrUpcoming = campaigns
            .OrderByDescending(campaign => campaign.IsLive)
            .ThenBy(campaign => campaign.SortOrder)
            .ThenBy(campaign => campaign.StartsAtUtc)
            .FirstOrDefault();

        return currentOrUpcoming ??
               await GetMostRecentExpiredCampaignAsync(utcNow);
    }

    public async Task<FlashSaleCampaignViewModel?> GetMostRecentExpiredCampaignAsync(
        DateTime utcNow)
    {
        utcNow = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var sale = await _flashSales
            .Find(candidate => candidate.IsActive &&
                               candidate.EndsAtUtc <= utcNow)
            .SortByDescending(candidate => candidate.EndsAtUtc)
            .FirstOrDefaultAsync();

        if (sale?.Id == null)
            return null;

        return new FlashSaleCampaignViewModel
        {
            Id = sale.Id,
            Name = sale.Name,
            StartsAtUtc = DateTime.SpecifyKind(
                sale.StartsAtUtc,
                DateTimeKind.Utc),
            EndsAtUtc = DateTime.SpecifyKind(
                sale.EndsAtUtc,
                DateTimeKind.Utc),
            ServerNowUtc = utcNow,
            IsLive = false,
            SortOrder = sale.SortOrder
        };
    }

    public async Task<FlashSaleOffer?> GetActiveOfferForBookAsync(
        string bookId,
        decimal currentPrice,
        DateTime utcNow)
    {
        if (!ObjectId.TryParse(bookId, out _) || currentPrice <= 0)
            return null;

        utcNow = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return await FindActiveOfferAsync(
            null,
            bookId,
            currentPrice,
            utcNow);
    }

    private async Task<FlashSaleOffer?> FindActiveOfferAsync(
        string? flashSaleId,
        string bookId,
        decimal currentPrice,
        DateTime utcNow)
    {
        var filters = new List<FilterDefinition<FlashSale>>
        {
            Builders<FlashSale>.Filter.Eq(sale => sale.IsActive, true),
            Builders<FlashSale>.Filter.Lte(sale => sale.StartsAtUtc, utcNow),
            Builders<FlashSale>.Filter.Gt(sale => sale.EndsAtUtc, utcNow),
            Builders<FlashSale>.Filter.ElemMatch(
                sale => sale.Items,
                item => item.BookId == bookId && item.IsActive)
        };
        if (flashSaleId != null)
            filters.Add(Builders<FlashSale>.Filter.Eq(
                sale => sale.Id,
                flashSaleId));

        var matchingSales = await _flashSales
            .Find(Builders<FlashSale>.Filter.And(filters))
            .SortBy(sale => sale.SortOrder)
            .ThenBy(sale => sale.EndsAtUtc)
            .ToListAsync();

        foreach (var sale in matchingSales)
        {
            var item = sale.Items.FirstOrDefault(candidate =>
                candidate.BookId == bookId &&
                candidate.IsActive &&
                candidate.FlashPrice > 0 &&
                candidate.FlashPrice < currentPrice);

            if (item == null || sale.Id == null)
                continue;

            return new FlashSaleOffer(
                sale.Id,
                sale.Name,
                bookId,
                item.FlashPrice,
                item.MaximumQuantity,
                item.SoldQuantity);
        }

        return null;
    }

    public async Task<bool> TryReserveQuantityAsync(
        FlashSaleOffer offer,
        int quantity)
    {
        if (quantity <= 0 ||
            !ObjectId.TryParse(offer.FlashSaleId, out _) ||
            !ObjectId.TryParse(offer.BookId, out _))
        {
            return false;
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var attemptNow = DateTime.UtcNow;
            var latestOffer = await FindActiveOfferAsync(
                offer.FlashSaleId,
                offer.BookId,
                decimal.MaxValue,
                attemptNow);

            if (latestOffer == null ||
                latestOffer.FlashPrice != offer.FlashPrice ||
                (latestOffer.RemainingQuantity is int remaining &&
                 quantity > remaining))
            {
                return false;
            }

            var filter = Builders<FlashSale>.Filter.And(
                Builders<FlashSale>.Filter.Eq(
                    sale => sale.Id,
                    latestOffer.FlashSaleId),
                Builders<FlashSale>.Filter.Eq(sale => sale.IsActive, true),
                Builders<FlashSale>.Filter.Lte(
                    sale => sale.StartsAtUtc,
                    attemptNow),
                Builders<FlashSale>.Filter.Gt(
                    sale => sale.EndsAtUtc,
                    attemptNow),
                Builders<FlashSale>.Filter.ElemMatch(
                    sale => sale.Items,
                    item => item.BookId == offer.BookId &&
                            item.IsActive &&
                            item.FlashPrice == latestOffer.FlashPrice &&
                            item.SoldQuantity == latestOffer.SoldQuantity &&
                            item.MaximumQuantity == latestOffer.MaximumQuantity));
            var update = Builders<FlashSale>.Update
                .Inc("items.$.soldQuantity", quantity)
                .Set(sale => sale.UpdatedAt, attemptNow);
            var result = await _flashSales.UpdateOneAsync(filter, update);

            if (result.ModifiedCount > 0)
                return true;
        }

        return false;
    }

    public async Task<bool> ReleaseReservedQuantityAsync(
        string flashSaleId,
        string bookId,
        int quantity)
    {
        if (quantity <= 0 ||
            !ObjectId.TryParse(flashSaleId, out _) ||
            !ObjectId.TryParse(bookId, out _))
        {
            return false;
        }

        var filter = Builders<FlashSale>.Filter.And(
            Builders<FlashSale>.Filter.Eq(sale => sale.Id, flashSaleId),
            Builders<FlashSale>.Filter.ElemMatch(
                sale => sale.Items,
                item => item.BookId == bookId &&
                        item.SoldQuantity >= quantity));
        var update = Builders<FlashSale>.Update
            .Inc("items.$.soldQuantity", -quantity)
            .Set(sale => sale.UpdatedAt, DateTime.UtcNow);
        var result = await _flashSales.UpdateOneAsync(filter, update);

        if (result.ModifiedCount > 0)
            return true;

        return await _flashSales
            .Find(sale => sale.Id == flashSaleId)
            .FirstOrDefaultAsync() == null;
    }

    private static void PreserveSoldItems(
        FlashSale existing,
        FlashSale updated)
    {
        var existingByBookId = existing.Items
            .GroupBy(item => item.BookId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(),
                StringComparer.Ordinal);

        foreach (var item in updated.Items)
        {
            if (existingByBookId.TryGetValue(item.BookId, out var previous))
                item.SoldQuantity = previous.SoldQuantity;
        }

        var submittedBookIds = updated.Items
            .Select(item => item.BookId)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var previous in existing.Items.Where(item =>
                     item.SoldQuantity > 0 &&
                     !submittedBookIds.Contains(item.BookId)))
        {
            updated.Items.Add(new FlashSaleItem
            {
                BookId = previous.BookId,
                FlashPrice = previous.FlashPrice,
                MaximumQuantity = previous.MaximumQuantity,
                SoldQuantity = previous.SoldQuantity,
                SortOrder = previous.SortOrder,
                IsActive = false
            });
        }
    }
}

public sealed record FlashSaleOffer(
    string FlashSaleId,
    string Name,
    string BookId,
    decimal FlashPrice,
    int? MaximumQuantity,
    int SoldQuantity)
{
    public int? RemainingQuantity => MaximumQuantity.HasValue
        ? Math.Max(0, MaximumQuantity.Value - SoldQuantity)
        : null;
}
