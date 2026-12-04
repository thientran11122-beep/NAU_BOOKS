using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Areas.Admin.Models;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public sealed class FlashSalesController : Controller
{
    private static readonly TimeSpan VietnamUtcOffset = TimeSpan.FromHours(7);
    private readonly FlashSaleService _flashSaleService;
    private readonly BookService _bookService;
    private readonly CategoryService _categoryService;
    private readonly ILogger<FlashSalesController> _logger;

    public FlashSalesController(
        FlashSaleService flashSaleService,
        BookService bookService,
        CategoryService categoryService,
        ILogger<FlashSalesController> logger)
    {
        _flashSaleService = flashSaleService;
        _bookService = bookService;
        _categoryService = categoryService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        try
        {
            return View(await _flashSaleService.GetAllAsync());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải danh sách chương trình Flash Sale.");
            TempData["Error"] = "Không thể tải dữ liệu Flash Sale. Vui lòng thử lại.";
            return View(new List<FlashSale>());
        }
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var localNow = DateTime.SpecifyKind(
            DateTime.UtcNow.Add(VietnamUtcOffset),
            DateTimeKind.Unspecified);
        var model = new FlashSaleEditViewModel
        {
            StartsAtLocal = localNow.AddMinutes(5),
            EndsAtLocal = localNow.AddHours(2)
        };
        await PopulateFormDataAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(FlashSaleEditViewModel model)
    {
        model.Items ??= new List<FlashSaleItemInputViewModel>();
        await PrepareFormAsync(model, null);

        if (!ModelState.IsValid)
            return View(model);

        try
        {
            await _flashSaleService.CreateAsync(ToFlashSale(model));
            TempData["Success"] = "Đã tạo chương trình Flash Sale.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tạo chương trình Flash Sale {Name}.", model.Name);
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu chương trình Flash Sale. Vui lòng kiểm tra kết nối dữ liệu và thử lại.");
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var sale = await _flashSaleService.GetByIdAsync(id);
        if (sale == null)
            return NotFound();

        var model = new FlashSaleEditViewModel
        {
            Id = sale.Id,
            Name = sale.Name,
            ExpectedUpdatedAtTicks = sale.UpdatedAt.Ticks,
            StartsAtLocal = ToVietnamLocal(sale.StartsAtUtc),
            EndsAtLocal = ToVietnamLocal(sale.EndsAtUtc),
            SortOrder = sale.SortOrder,
            IsActive = sale.IsActive,
            Items = sale.Items
                .Where(item => item.IsActive)
                .OrderBy(item => item.SortOrder)
                .Select(item => new FlashSaleItemInputViewModel
                {
                    BookId = item.BookId,
                    FlashPrice = item.FlashPrice,
                    MaximumQuantity = item.MaximumQuantity,
                    SortOrder = item.SortOrder
                })
                .ToList()
        };
        await PopulateFormDataAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, FlashSaleEditViewModel model)
    {
        var existing = await _flashSaleService.GetByIdAsync(id);
        if (existing == null)
            return NotFound();

        model.Id = id;
        model.Items ??= new List<FlashSaleItemInputViewModel>();
        await PrepareFormAsync(model, existing);

        if (!ModelState.IsValid)
            return View(model);

        try
        {
            var updated = await _flashSaleService.UpdateAsync(
                id,
                ToFlashSale(model),
                model.ExpectedUpdatedAtTicks);
            if (!updated)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Dữ liệu chương trình vừa được thay đổi bởi yêu cầu khác. Hãy tải lại trang và thử lại.");
                await PopulateFormDataAsync(model);
                return View(model);
            }

            TempData["Success"] = "Đã cập nhật chương trình Flash Sale.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể cập nhật chương trình Flash Sale {FlashSaleId}.", id);
            ModelState.AddModelError(
                string.Empty,
                "Không thể lưu thay đổi Flash Sale. Vui lòng thử lại.");
            await PopulateFormDataAsync(model);
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(string id)
    {
        try
        {
            var sale = await _flashSaleService.GetByIdAsync(id);
            if (sale == null)
            {
                TempData["Error"] = "Không tìm thấy chương trình hoặc trạng thái vừa thay đổi.";
            }
            else if (!sale.IsActive &&
                     await GetActivationErrorAsync(sale) is string activationError)
            {
                TempData["Error"] = activationError;
            }
            else if (await _flashSaleService.ToggleStatusAsync(id))
            {
                TempData["Success"] = "Đã cập nhật trạng thái chương trình Flash Sale.";
            }
            else
            {
                TempData["Error"] = "Trạng thái vừa thay đổi. Hãy tải lại trang.";
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể đổi trạng thái Flash Sale {FlashSaleId}.", id);
            TempData["Error"] = "Không thể cập nhật trạng thái Flash Sale.";
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<string?> GetActivationErrorAsync(FlashSale sale)
    {
        var now = DateTime.UtcNow;
        if (sale.EndsAtUtc <= now || sale.EndsAtUtc <= sale.StartsAtUtc)
            return "Không thể bật chương trình đã kết thúc hoặc có thời gian không hợp lệ.";

        var items = sale.Items.Where(item => item.IsActive).ToList();
        if (items.Count == 0)
            return "Không thể bật chương trình chưa có sản phẩm.";

        var books = await _bookService.GetByIdsAsync(
            items.Select(item => item.BookId));
        var booksById = books
            .Where(book => book.Id != null)
            .ToDictionary(book => book.Id!, StringComparer.Ordinal);

        foreach (var item in items)
        {
            if (!booksById.TryGetValue(item.BookId, out var book) ||
                !book.IsActive ||
                book.Stock <= 0 ||
                item.FlashPrice <= 0 ||
                item.FlashPrice >= book.Price ||
                (item.MaximumQuantity.HasValue &&
                 item.MaximumQuantity.Value < item.SoldQuantity))
            {
                return "Một hoặc nhiều sách không còn hợp lệ cho Flash Sale. Hãy sửa danh sách sản phẩm trước khi bật.";
            }
        }

        var itemIds = items
            .Select(item => item.BookId)
            .ToHashSet(StringComparer.Ordinal);
        var overlapping = (await _flashSaleService.GetAllAsync())
            .Any(other =>
                other.Id != sale.Id &&
                other.IsActive &&
                other.StartsAtUtc < sale.EndsAtUtc &&
                other.EndsAtUtc > sale.StartsAtUtc &&
                other.Items.Any(item =>
                    item.IsActive && itemIds.Contains(item.BookId)));

        return overlapping
            ? "Không thể bật chương trình vì một hoặc nhiều sách đang nằm trong Flash Sale khác có thời gian giao nhau."
            : null;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        try
        {
            if (!await _flashSaleService.DeleteAsync(id))
                TempData["Error"] = "Không tìm thấy chương trình Flash Sale.";
            else
                TempData["Success"] = "Đã xóa chương trình Flash Sale.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể xóa Flash Sale {FlashSaleId}.", id);
            TempData["Error"] = "Không thể xóa chương trình Flash Sale.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> SearchBooks(
        string? query,
        string? categoryId)
    {
        try
        {
            query = query?.Trim();
            if (query?.Length > 100)
                query = query[..100];

            var books = await _bookService.SearchActiveAsync(
                query,
                categoryId,
                40);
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
                stock = book.Stock,
                categoryName = categoryNames.TryGetValue(book.Category, out var name)
                    ? name
                    : string.Empty
            }));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tìm sách để thêm vào Flash Sale.");
            return Problem(
                title: "Không thể tìm sách",
                detail: "Vui lòng thử lại sau khi kiểm tra kết nối dữ liệu.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private async Task ValidateFormAsync(
        FlashSaleEditViewModel model,
        FlashSale? existing)
    {
        if (model.StartsAtLocal.Year < 2000 ||
            model.EndsAtLocal.Year < 2000 ||
            model.EndsAtLocal <= model.StartsAtLocal)
        {
            ModelState.AddModelError(
                nameof(model.EndsAtLocal),
                "Thời gian kết thúc phải sau thời gian bắt đầu.");
        }

        if (model.Items.Count == 0)
        {
            ModelState.AddModelError(
                nameof(model.Items),
                "Hãy chọn ít nhất một cuốn sách cho chương trình.");
            return;
        }

        if (model.Items.Count > 50)
        {
            ModelState.AddModelError(
                nameof(model.Items),
                "Mỗi chương trình hỗ trợ tối đa 50 sản phẩm.");
            return;
        }

        var duplicateBookIds = model.Items
            .GroupBy(item => item.BookId, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var duplicateId in duplicateBookIds)
        {
            var index = model.Items.FindIndex(item => item.BookId == duplicateId);
            ModelState.AddModelError(
                $"Items[{index}].BookId",
                "Không thể chọn trùng một cuốn sách.");
        }

        var validIds = model.Items
            .Select(item => item.BookId)
            .Where(id => MongoDB.Bson.ObjectId.TryParse(id, out _))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var books = await _bookService.GetByIdsAsync(validIds);
        var booksById = books
            .Where(book => book.Id != null)
            .ToDictionary(book => book.Id!, StringComparer.Ordinal);
        var existingItems = existing?.Items
            .ToDictionary(item => item.BookId, StringComparer.Ordinal)
            ?? new Dictionary<string, FlashSaleItem>(StringComparer.Ordinal);

        for (var index = 0; index < model.Items.Count; index++)
        {
            var item = model.Items[index];
            if (!MongoDB.Bson.ObjectId.TryParse(item.BookId, out _) ||
                !booksById.TryGetValue(item.BookId, out var book))
            {
                ModelState.AddModelError(
                    $"Items[{index}].BookId",
                    "Sách không tồn tại trong kho sách.");
                continue;
            }

            if (!book.IsActive || book.Stock <= 0)
            {
                ModelState.AddModelError(
                    $"Items[{index}].BookId",
                    "Không thể thêm sách đã ngừng kinh doanh hoặc hết hàng.");
            }

            if (item.FlashPrice <= 0 || item.FlashPrice >= book.Price)
            {
                ModelState.AddModelError(
                    $"Items[{index}].FlashPrice",
                    $"Giá Flash Sale phải lớn hơn 0 và thấp hơn giá hiện tại ({book.Price:N0} đ).");
            }

            if (existingItems.TryGetValue(item.BookId, out var previous) &&
                item.MaximumQuantity.HasValue &&
                item.MaximumQuantity.Value < previous.SoldQuantity)
            {
                ModelState.AddModelError(
                    $"Items[{index}].MaximumQuantity",
                    $"Giới hạn không thể thấp hơn {previous.SoldQuantity} sản phẩm đã bán trong chương trình.");
            }
        }

        if (model.IsActive)
        {
            var startsAtUtc = ToUtc(model.StartsAtLocal);
            var endsAtUtc = ToUtc(model.EndsAtLocal);
            var selectedBookIds = model.Items
                .Select(item => item.BookId)
                .ToHashSet(StringComparer.Ordinal);

            var overlappingSale = (await _flashSaleService.GetAllAsync())
                .Where(sale =>
                    sale.IsActive &&
                    sale.Id != existing?.Id &&
                    sale.StartsAtUtc < endsAtUtc &&
                    sale.EndsAtUtc > startsAtUtc)
                .FirstOrDefault(sale => sale.Items.Any(item =>
                    item.IsActive && selectedBookIds.Contains(item.BookId)));

            if (overlappingSale != null)
            {
                ModelState.AddModelError(
                    nameof(model.Items),
                    $"Một hoặc nhiều sách đã nằm trong chương trình đang giao nhau: {overlappingSale.Name}.");
            }
        }
    }

    private async Task PrepareFormAsync(
        FlashSaleEditViewModel model,
        FlashSale? existing)
    {
        try
        {
            await ValidateFormAsync(model, existing);
            await PopulateFormDataAsync(model);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Không thể xác thực hoặc nạp dữ liệu cho biểu mẫu Flash Sale {FlashSaleId}.",
                model.Id);
            model.Categories = new List<Category>();
            model.SelectedBooks = new List<Book>();
            ModelState.AddModelError(
                string.Empty,
                "Không thể kiểm tra sách hoặc kết nối dữ liệu. Vui lòng thử lại.");
        }
    }

    private async Task PopulateFormDataAsync(FlashSaleEditViewModel model)
    {
        model.Categories = await _categoryService.GetActiveAsync();
        var bookIds = model.Items
            .Select(item => item.BookId)
            .Where(id => MongoDB.Bson.ObjectId.TryParse(id, out _))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        model.SelectedBooks = await _bookService.GetByIdsAsync(bookIds);
    }

    private static FlashSale ToFlashSale(FlashSaleEditViewModel model) => new()
    {
        Id = model.Id,
        Name = model.Name.Trim(),
        StartsAtUtc = ToUtc(model.StartsAtLocal),
        EndsAtUtc = ToUtc(model.EndsAtLocal),
        SortOrder = model.SortOrder,
        IsActive = model.IsActive,
        Items = model.Items
            .Select(item => new FlashSaleItem
            {
                BookId = item.BookId,
                FlashPrice = item.FlashPrice,
                MaximumQuantity = item.MaximumQuantity,
                SortOrder = item.SortOrder,
                IsActive = true
            })
            .ToList()
    };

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
