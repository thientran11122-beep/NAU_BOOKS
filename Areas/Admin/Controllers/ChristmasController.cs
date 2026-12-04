using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Areas.Admin.Models;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public sealed class ChristmasController : Controller
{
    private static readonly TimeSpan VietnamUtcOffset = TimeSpan.FromHours(7);
    private readonly ChristmasService _christmasService;
    private readonly ChristmasImageService _imageService;
    private readonly BookService _bookService;
    private readonly CategoryService _categoryService;
    private readonly ILogger<ChristmasController> _logger;

    public ChristmasController(
        ChristmasService christmasService,
        ChristmasImageService imageService,
        BookService bookService,
        CategoryService categoryService,
        ILogger<ChristmasController> logger)
    {
        _christmasService = christmasService;
        _imageService = imageService;
        _bookService = bookService;
        _categoryService = categoryService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        try
        {
            return View(await _christmasService.GetAllAsync());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải danh sách chiến dịch Giáng Sinh.");
            TempData["Error"] = "Không thể tải chiến dịch Giáng Sinh. Vui lòng thử lại.";
            return View(new List<ChristmasCampaign>());
        }
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var localNow = ToVietnamLocal(DateTime.UtcNow);
        var model = new ChristmasEditViewModel
        {
            StartsAtLocal = localNow.AddMinutes(5),
            EndsAtLocal = localNow.AddDays(30)
        };
        await PopulateFormDataAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ChristmasEditViewModel model)
    {
        NormalizeForm(model);
        await PrepareFormAsync(model, null);
        if (!ModelState.IsValid)
            return View(model);

        var uploadedImages = new List<string>();
        try
        {
            var heroBanners = await SaveImagesAsync(
                model.HeroBannerFiles,
                uploadedImages);
            if (heroBanners.Count == 0)
            {
                ModelState.AddModelError(
                    nameof(model.HeroBannerFiles),
                    "Hãy tải lên ít nhất một ảnh banner lớn.");
                await PopulateFormDataAsync(model);
                return View(model);
            }

            var decorationImageUrl = await SaveOptionalImageAsync(
                model.DecorationImageFile,
                uploadedImages);
            var promotionBannerUrl = await SaveOptionalImageAsync(
                model.PromotionBannerFile,
                uploadedImages);
            var categories = await SaveCategoriesAsync(
                model.Categories,
                existing: null,
                uploadedImages);
            await _christmasService.CreateAsync(ToCampaign(
                model,
                heroBanners,
                decorationImageUrl,
                promotionBannerUrl,
                categories,
                existing: null));

            TempData["Success"] = "Đã tạo chiến dịch Không gian Giáng Sinh.";
            return RedirectToAction(nameof(Index));
        }
        catch (InvalidDataException ex)
        {
            _imageService.DeleteManagedImages(uploadedImages);
            ModelState.AddModelError(string.Empty, ex.Message);
            await PopulateFormDataAsync(model);
            return View(model);
        }
        catch (Exception ex)
        {
            _imageService.DeleteManagedImages(uploadedImages);
            _logger.LogError(
                ex,
                "Không thể tạo chiến dịch Giáng Sinh {CampaignName}.",
                model.Name);
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu chiến dịch. Vui lòng thử lại sau khi kiểm tra kết nối dữ liệu.");
            await PopulateFormDataAsync(model);
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var campaign = await _christmasService.GetByIdAsync(id);
        if (campaign == null)
            return NotFound();

        var model = ToEditViewModel(campaign);
        await PopulateFormDataAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, ChristmasEditViewModel model)
    {
        var existing = await _christmasService.GetByIdAsync(id);
        if (existing == null)
            return NotFound();

        model.Id = id;
        NormalizeForm(model);
        if (model.ExpectedUpdatedAtTicks != existing.UpdatedAt.Ticks)
        {
            ModelState.AddModelError(
                string.Empty,
                "Chiến dịch vừa được cập nhật ở nơi khác. Hãy tải lại trang trước khi lưu.");
        }

        await PrepareFormAsync(model, existing);
        if (!ModelState.IsValid)
            return View(model);

        var previousImages = GetImageUrls(existing).ToList();
        var uploadedImages = new List<string>();
        try
        {
            var heroBanners = model.HeroBannerUrls
                .Where(url => !string.IsNullOrWhiteSpace(url))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            heroBanners.AddRange(await SaveImagesAsync(
                model.HeroBannerFiles,
                uploadedImages));
            if (model.IsActive && heroBanners.Count == 0)
            {
                ModelState.AddModelError(
                    nameof(model.HeroBannerUrls),
                    "Chiến dịch đang bật phải có ít nhất một ảnh banner lớn.");
                await PopulateFormDataAsync(model);
                return View(model);
            }

            var decorationImageUrl = await GetUpdatedOptionalImageAsync(
                model.DecorationImageFile,
                model.RemoveDecorationImage,
                existing.DecorationImageUrl,
                uploadedImages);
            var promotionBannerUrl = await GetUpdatedOptionalImageAsync(
                model.PromotionBannerFile,
                model.RemovePromotionBanner,
                existing.PromotionBannerUrl,
                uploadedImages);
            var categories = await SaveCategoriesAsync(
                model.Categories,
                existing,
                uploadedImages);
            var campaign = ToCampaign(
                model,
                heroBanners,
                decorationImageUrl,
                promotionBannerUrl,
                categories,
                existing);

            if (!await _christmasService.UpdateAsync(
                    id,
                    existing.UpdatedAt,
                    campaign))
            {
                _imageService.DeleteManagedImages(uploadedImages);
                ModelState.AddModelError(
                    string.Empty,
                    "Chiến dịch vừa được cập nhật ở nơi khác. Hãy tải lại trang và thử lại.");
                await PopulateFormDataAsync(model);
                return View(model);
            }

            var retainedImages = GetImageUrls(campaign)
                .ToHashSet(StringComparer.Ordinal);
            _imageService.DeleteManagedImages(
                previousImages.Where(url => !retainedImages.Contains(url)));
            TempData["Success"] = "Đã cập nhật chiến dịch Giáng Sinh.";
            return RedirectToAction(nameof(Index));
        }
        catch (InvalidDataException ex)
        {
            _imageService.DeleteManagedImages(uploadedImages);
            ModelState.AddModelError(string.Empty, ex.Message);
            await PopulateFormDataAsync(model);
            return View(model);
        }
        catch (Exception ex)
        {
            _imageService.DeleteManagedImages(uploadedImages);
            _logger.LogError(
                ex,
                "Không thể cập nhật chiến dịch Giáng Sinh {CampaignId}.",
                id);
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu thay đổi chiến dịch. Vui lòng thử lại.");
            await PopulateFormDataAsync(model);
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Preview(string id)
    {
        var campaign = await _christmasService.GetByIdAsync(id);
        if (campaign == null)
            return NotFound();

        var model = await _christmasService.BuildHomeViewModelAsync(
            campaign,
            isPreview: true);
        model ??= new ChristmasHomeViewModel
        {
            CampaignId = campaign.Id ?? string.Empty,
            Name = campaign.Name,
            DisplayTitle = campaign.DisplayTitle,
            ShortDescription = campaign.ShortDescription,
            IsPreview = true
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(string id)
    {
        try
        {
            var campaign = await _christmasService.GetByIdAsync(id);
            if (campaign == null)
            {
                TempData["Error"] = "Không tìm thấy chiến dịch Giáng Sinh.";
                return RedirectToAction(nameof(Index));
            }

            var isActive = !campaign.IsActive;
            if (isActive &&
                (campaign.EndsAtUtc <= DateTime.UtcNow ||
                 campaign.EndsAtUtc <= campaign.StartsAtUtc ||
                 campaign.HeroBanners.Count == 0))
            {
                TempData["Error"] =
                    "Không thể bật chiến dịch đã kết thúc, có thời gian không hợp lệ hoặc thiếu banner lớn.";
                return RedirectToAction(nameof(Index));
            }

            if (!await _christmasService.SetActiveAsync(id, isActive))
                TempData["Error"] = "Trạng thái vừa thay đổi. Hãy tải lại trang.";
            else
                TempData["Success"] = "Đã cập nhật trạng thái chiến dịch.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể đổi trạng thái chiến dịch Giáng Sinh {CampaignId}.", id);
            TempData["Error"] = "Không thể cập nhật trạng thái chiến dịch.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        try
        {
            var campaign = await _christmasService.GetByIdAsync(id);
            if (campaign == null || !await _christmasService.DeleteAsync(id))
            {
                TempData["Error"] = "Không tìm thấy chiến dịch Giáng Sinh.";
                return RedirectToAction(nameof(Index));
            }

            _imageService.DeleteManagedImages(GetImageUrls(campaign));
            TempData["Success"] = "Đã xóa chiến dịch Giáng Sinh.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể xóa chiến dịch Giáng Sinh {CampaignId}.", id);
            TempData["Error"] = "Không thể xóa chiến dịch Giáng Sinh.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> SearchBooks(string? query, string? categoryId)
    {
        try
        {
            query = query?.Trim();
            if (query?.Length > 100)
                query = query[..100];

            var books = await _bookService.SearchActiveAsync(
                query,
                categoryId,
                limit: 50);
            var categories = await _categoryService.GetActiveAsync();
            var categoryNames = categories
                .Where(category => category.Id != null)
                .ToDictionary(category => category.Id!, category => category.Name);

            return Json(books.Select(book => new
            {
                id = book.Id,
                title = book.Title,
                author = book.Author,
                isbn = book.ISBN,
                imageUrl = book.ImageUrl,
                price = book.Price,
                originalPrice = book.OriginalPrice,
                stock = book.Stock,
                categoryName = categoryNames.TryGetValue(book.Category, out var name)
                    ? name
                    : string.Empty
            }));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tìm sách cho chiến dịch Giáng Sinh.");
            return Problem(
                title: "Không thể tìm sách",
                detail: "Vui lòng thử lại sau khi kiểm tra kết nối dữ liệu.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private async Task PrepareFormAsync(
        ChristmasEditViewModel model,
        ChristmasCampaign? existing)
    {
        ValidateImageReferences(model, existing);
        if (ModelState.IsValid)
        {
            try
            {
                await ValidateCampaignAsync(model);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Không thể xác thực chiến dịch Giáng Sinh {CampaignId}.",
                    model.Id);
                ModelState.AddModelError(
                    string.Empty,
                    "Không thể kiểm tra sách hoặc danh mục. Vui lòng thử lại.");
            }
        }

        await PopulateFormDataAsync(model);
    }

    private async Task ValidateCampaignAsync(ChristmasEditViewModel model)
    {
        if (model.StartsAtLocal.Year < 2000 ||
            model.EndsAtLocal.Year < 2000 ||
            model.EndsAtLocal <= model.StartsAtLocal)
        {
            ModelState.AddModelError(
                nameof(model.EndsAtLocal),
                "Ngày kết thúc phải sau ngày bắt đầu.");
        }

        if (model.HeroBannerUrls.Count +
            model.HeroBannerFiles.Count(file => file.Length > 0) == 0)
        {
            ModelState.AddModelError(
                nameof(model.HeroBannerFiles),
                "Chiến dịch đang bật phải có ít nhất một ảnh banner lớn.");
        }

        var duplicateHeroUrls = model.HeroBannerUrls
            .Where(url => !string.IsNullOrWhiteSpace(url))
            .GroupBy(url => url, StringComparer.Ordinal)
            .Any(group => group.Count() > 1);
        if (duplicateHeroUrls)
        {
            ModelState.AddModelError(
                nameof(model.HeroBannerUrls),
                "Không thể thêm trùng ảnh banner.");
        }

        var duplicateCategoryNames = model.Categories
            .Where(category => !string.IsNullOrWhiteSpace(category.Name))
            .GroupBy(category => category.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1);
        foreach (var duplicate in duplicateCategoryNames)
        {
            var index = model.Categories.FindIndex(
                category => string.Equals(
                    category.Name?.Trim(),
                    duplicate.Key,
                    StringComparison.OrdinalIgnoreCase));
            ModelState.AddModelError(
                $"Categories[{index}].Name",
                "Tên danh mục Giáng Sinh không được trùng.");
        }

        var duplicateCategoryIds = model.Categories
            .GroupBy(category => category.Id, StringComparer.Ordinal)
            .Where(group => group.Count() > 1);
        foreach (var duplicate in duplicateCategoryIds)
        {
            var index = model.Categories.FindIndex(
                category => category.Id == duplicate.Key);
            ModelState.AddModelError(
                $"Categories[{index}].Id",
                "Danh mục Giáng Sinh bị trùng mã.");
        }

        var categoryIds = model.Categories
            .Select(category => category.Id)
            .Where(id => Guid.TryParse(id, out _))
            .ToHashSet(StringComparer.Ordinal);
        var bookCategories = await _categoryService.GetActiveAsync();
        var bookCategoryIds = bookCategories
            .Where(category => category.Id != null)
            .Select(category => category.Id!)
            .ToHashSet(StringComparer.Ordinal);

        for (var index = 0; index < model.Categories.Count; index++)
        {
            var category = model.Categories[index];
            if (!Guid.TryParse(category.Id, out _))
            {
                ModelState.AddModelError(
                    $"Categories[{index}].Id",
                    "Mã danh mục không hợp lệ.");
            }

            if (!string.IsNullOrWhiteSpace(category.BookCategoryId) &&
                !bookCategoryIds.Contains(category.BookCategoryId))
            {
                ModelState.AddModelError(
                    $"Categories[{index}].BookCategoryId",
                    "Danh mục sách được liên kết không còn hoạt động.");
            }
        }

        var duplicateBookIds = model.Products
            .GroupBy(product => product.BookId, StringComparer.Ordinal)
            .Where(group => group.Count() > 1);
        foreach (var duplicate in duplicateBookIds)
        {
            var index = model.Products.FindIndex(
                product => product.BookId == duplicate.Key);
            ModelState.AddModelError(
                $"Products[{index}].BookId",
                "Không thể chọn trùng một cuốn sách.");
        }

        for (var index = 0; index < model.Products.Count; index++)
        {
            var product = model.Products[index];
            if (!string.IsNullOrWhiteSpace(product.ChristmasCategoryId) &&
                !categoryIds.Contains(product.ChristmasCategoryId))
            {
                ModelState.AddModelError(
                    $"Products[{index}].ChristmasCategoryId",
                    "Danh mục sản phẩm không tồn tại trong chiến dịch.");
            }
        }

        var bookIds = model.Products
            .Select(product => product.BookId)
            .Where(id => MongoDB.Bson.ObjectId.TryParse(id, out _))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var books = await _bookService.GetByIdsAsync(bookIds);
        var booksById = books
            .Where(book => book.Id != null)
            .ToDictionary(book => book.Id!, StringComparer.Ordinal);

        for (var index = 0; index < model.Products.Count; index++)
        {
            var product = model.Products[index];
            if (!MongoDB.Bson.ObjectId.TryParse(product.BookId, out _) ||
                !booksById.TryGetValue(product.BookId, out var book))
            {
                ModelState.AddModelError(
                    $"Products[{index}].BookId",
                    "Sách không tồn tại trong kho sách.");
            }
            else if (!book.IsActive)
            {
                ModelState.AddModelError(
                    $"Products[{index}].BookId",
                    $"Sách “{book.Title}” đã ngừng kinh doanh.");
            }
        }
    }

    private void ValidateImageReferences(
        ChristmasEditViewModel model,
        ChristmasCampaign? existing)
    {
        if (existing == null)
        {
            if (model.HeroBannerUrls.Count > 0 ||
                !string.IsNullOrWhiteSpace(model.DecorationImageUrl) ||
                !string.IsNullOrWhiteSpace(model.PromotionBannerUrl) ||
                model.Categories.Any(category =>
                    !string.IsNullOrWhiteSpace(category.ImageUrl)))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Ảnh có sẵn không được gửi từ biểu mẫu tạo mới.");
            }
            return;
        }

        var existingHeroBanners = existing.HeroBanners
            .ToHashSet(StringComparer.Ordinal);
        if (model.HeroBannerUrls.Any(url => !existingHeroBanners.Contains(url)))
        {
            ModelState.AddModelError(
                nameof(model.HeroBannerUrls),
                "Danh sách banner chứa ảnh không thuộc chiến dịch này.");
        }

        if (!MatchesExistingImage(
                model.DecorationImageUrl,
                existing.DecorationImageUrl) ||
            !MatchesExistingImage(
                model.PromotionBannerUrl,
                existing.PromotionBannerUrl))
        {
            ModelState.AddModelError(
                string.Empty,
                "Ảnh trang trí hoặc banner ưu đãi không thuộc chiến dịch này.");
        }

        var existingCategories = existing.Categories
            .GroupBy(category => category.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToDictionary(category => category.Id, StringComparer.Ordinal);
        foreach (var category in model.Categories)
        {
            if (existingCategories.TryGetValue(category.Id, out var oldCategory))
            {
                if (!MatchesExistingImage(category.ImageUrl, oldCategory.ImageUrl))
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "Ảnh danh mục không thuộc chiến dịch này.");
                }
            }
            else if (!string.IsNullOrWhiteSpace(category.ImageUrl))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Danh mục mới không thể tham chiếu ảnh đã lưu.");
            }
        }
    }

    private async Task PopulateFormDataAsync(ChristmasEditViewModel model)
    {
        try
        {
            model.Categories ??= new List<ChristmasCategoryInputViewModel>();
            model.Products ??= new List<ChristmasProductInputViewModel>();
            model.BookCategories = await _categoryService.GetActiveAsync();
            var bookIds = model.Products
                .Select(product => product.BookId)
                .Where(id => MongoDB.Bson.ObjectId.TryParse(id, out _))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            model.SelectedBooks = await _bookService.GetByIdsAsync(bookIds);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Không thể nạp dữ liệu biểu mẫu Giáng Sinh {CampaignId}.",
                model.Id);
            model.BookCategories = new List<Category>();
            model.SelectedBooks = new List<Book>();
            ModelState.AddModelError(
                string.Empty,
                "Không thể nạp sách hoặc danh mục. Vui lòng kiểm tra kết nối dữ liệu.");
        }
    }

    private async Task<List<string>> SaveImagesAsync(
        IEnumerable<IFormFile> files,
        ICollection<string> uploadedImages)
    {
        var urls = new List<string>();
        foreach (var file in files.Where(file => file != null && file.Length > 0))
        {
            var url = await _imageService.SaveAsync(
                file,
                HttpContext.RequestAborted);
            uploadedImages.Add(url);
            urls.Add(url);
        }

        return urls;
    }

    private async Task<string?> SaveOptionalImageAsync(
        IFormFile? file,
        ICollection<string> uploadedImages)
    {
        if (file == null || file.Length == 0)
            return null;

        var url = await _imageService.SaveAsync(
            file,
            HttpContext.RequestAborted);
        uploadedImages.Add(url);
        return url;
    }

    private async Task<string?> GetUpdatedOptionalImageAsync(
        IFormFile? file,
        bool removeImage,
        string? existingUrl,
        ICollection<string> uploadedImages)
    {
        var newUrl = await SaveOptionalImageAsync(file, uploadedImages);
        if (newUrl != null)
            return newUrl;

        return removeImage ? null : existingUrl;
    }

    private async Task<List<ChristmasCategory>> SaveCategoriesAsync(
        IEnumerable<ChristmasCategoryInputViewModel> inputs,
        ChristmasCampaign? existing,
        ICollection<string> uploadedImages)
    {
        var existingCategories = existing?.Categories
            .GroupBy(category => category.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToDictionary(category => category.Id, StringComparer.Ordinal)
            ?? new Dictionary<string, ChristmasCategory>(StringComparer.Ordinal);
        var categories = new List<ChristmasCategory>();

        foreach (var input in inputs)
        {
            existingCategories.TryGetValue(input.Id, out var previous);
            var imageUrl = await SaveOptionalImageAsync(
                input.ImageFile,
                uploadedImages);
            if (imageUrl == null)
                imageUrl = input.RemoveImage ? null : previous?.ImageUrl;

            categories.Add(new ChristmasCategory
            {
                Id = input.Id,
                Name = input.Name.Trim(),
                ImageUrl = imageUrl,
                BookCategoryId = input.BookCategoryId,
                SortOrder = input.SortOrder,
                IsActive = input.IsActive
            });
        }

        return categories;
    }

    private static ChristmasCampaign ToCampaign(
        ChristmasEditViewModel model,
        List<string> heroBanners,
        string? decorationImageUrl,
        string? promotionBannerUrl,
        List<ChristmasCategory> categories,
        ChristmasCampaign? existing) => new()
    {
        Id = existing?.Id,
        Name = model.Name.Trim(),
        DisplayTitle = model.DisplayTitle.Trim(),
        ShortDescription = model.ShortDescription.Trim(),
        HeroBanners = heroBanners,
        DecorationImageUrl = decorationImageUrl,
        PromotionBannerUrl = promotionBannerUrl,
        StartsAtUtc = ToUtc(model.StartsAtLocal),
        EndsAtUtc = ToUtc(model.EndsAtLocal),
        IsActive = model.IsActive,
        SortOrder = model.SortOrder,
        ProductDisplayLimit = model.ProductDisplayLimit,
        Categories = categories,
        Products = model.Products
            .Select(product => new ChristmasProductReference
            {
                BookId = product.BookId,
                ChristmasCategoryId = product.ChristmasCategoryId,
                IsFeatured = product.IsFeatured,
                SortOrder = product.SortOrder
            })
            .ToList(),
        CreatedAt = existing?.CreatedAt ?? DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    private static ChristmasEditViewModel ToEditViewModel(
        ChristmasCampaign campaign) => new()
    {
        Id = campaign.Id,
        ExpectedUpdatedAtTicks = campaign.UpdatedAt.Ticks,
        Name = campaign.Name,
        DisplayTitle = campaign.DisplayTitle,
        ShortDescription = campaign.ShortDescription,
        HeroBannerUrls = campaign.HeroBanners.ToList(),
        DecorationImageUrl = campaign.DecorationImageUrl,
        PromotionBannerUrl = campaign.PromotionBannerUrl,
        StartsAtLocal = ToVietnamLocal(campaign.StartsAtUtc),
        EndsAtLocal = ToVietnamLocal(campaign.EndsAtUtc),
        SortOrder = campaign.SortOrder,
        IsActive = campaign.IsActive,
        ProductDisplayLimit = campaign.ProductDisplayLimit,
        Categories = campaign.Categories
            .OrderBy(category => category.SortOrder)
            .Select(category => new ChristmasCategoryInputViewModel
            {
                Id = category.Id,
                Name = category.Name,
                ImageUrl = category.ImageUrl,
                BookCategoryId = category.BookCategoryId,
                SortOrder = category.SortOrder,
                IsActive = category.IsActive
            })
            .ToList(),
        Products = campaign.Products
            .OrderBy(product => product.SortOrder)
            .Select(product => new ChristmasProductInputViewModel
            {
                BookId = product.BookId,
                ChristmasCategoryId = product.ChristmasCategoryId,
                IsFeatured = product.IsFeatured,
                SortOrder = product.SortOrder
            })
            .ToList()
    };

    private static IEnumerable<string> GetImageUrls(ChristmasCampaign campaign) =>
        campaign.HeroBanners
            .Concat(new[]
            {
                campaign.DecorationImageUrl,
                campaign.PromotionBannerUrl
            }.OfType<string>())
            .Concat(campaign.Categories
                .Select(category => category.ImageUrl)
                .OfType<string>());

    private static bool MatchesExistingImage(string? posted, string? existing) =>
        string.IsNullOrWhiteSpace(posted) ||
        string.Equals(posted, existing, StringComparison.Ordinal);

    private static void NormalizeForm(ChristmasEditViewModel model)
    {
        model.HeroBannerUrls ??= new List<string>();
        model.HeroBannerFiles ??= new List<IFormFile>();
        model.Categories ??= new List<ChristmasCategoryInputViewModel>();
        model.Products ??= new List<ChristmasProductInputViewModel>();
    }

    private static DateTime ToUtc(DateTime localDateTime) =>
        new DateTimeOffset(
            DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified),
            VietnamUtcOffset).UtcDateTime;

    private static DateTime ToVietnamLocal(DateTime utcDateTime) =>
        DateTime.SpecifyKind(
            new DateTimeOffset(
                DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc))
                .ToOffset(VietnamUtcOffset)
                .DateTime,
            DateTimeKind.Unspecified);
}
