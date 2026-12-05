using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Areas.Admin.Models;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public sealed class CategoriesController : Controller
{
    private readonly CategoryService _categoryService;
    private readonly ILogger<CategoriesController> _logger;

    public CategoriesController(
        CategoryService categoryService,
        ILogger<CategoriesController> logger)
    {
        _categoryService = categoryService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        try
        {
            return View(await _categoryService.GetAllAsync());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải danh sách danh mục trong Admin.");
            TempData["Error"] = "Không thể tải danh sách danh mục. Vui lòng thử lại.";
            return View(new List<Category>());
        }
    }

    [HttpGet]
    public IActionResult Create() => View(new CategoryEditViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CategoryEditViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var name = model.Name.Trim();
        var slug = CreateSlug(name);
        try
        {
            if (await HasDuplicateAsync(name, slug, excludedId: null))
            {
                ModelState.AddModelError(nameof(model.Name), "Danh mục này đã tồn tại.");
                return View(model);
            }

            await _categoryService.CreateAsync(new Category
            {
                Name = name,
                Slug = slug,
                Description = model.Description.Trim(),
                IsActive = model.IsActive
            });
            TempData["Success"] = "Đã tạo danh mục.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tạo danh mục {CategoryName}.", name);
            ModelState.AddModelError(string.Empty, "Không thể lưu danh mục. Vui lòng thử lại.");
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var category = await _categoryService.GetByIdAsync(id);
        if (category == null)
            return NotFound();

        return View(new CategoryEditViewModel
        {
            Id = category.Id,
            Name = category.Name,
            Description = category.Description,
            IsActive = category.IsActive
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(CategoryEditViewModel model)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(model.Id))
            return View(model);

        var existingCategory = await _categoryService.GetByIdAsync(model.Id);
        if (existingCategory == null)
            return NotFound();

        var name = model.Name.Trim();
        var slug = CreateSlug(name);
        try
        {
            if (await HasDuplicateAsync(name, slug, model.Id))
            {
                ModelState.AddModelError(nameof(model.Name), "Danh mục này đã tồn tại.");
                return View(model);
            }

            var updated = await _categoryService.UpdateAsync(model.Id, new Category
            {
                Name = name,
                Slug = slug,
                Description = model.Description.Trim(),
                IsActive = model.IsActive
            });
            if (!updated)
                return NotFound();

            TempData["Success"] = "Đã cập nhật danh mục.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể cập nhật danh mục {CategoryId}.", model.Id);
            ModelState.AddModelError(string.Empty, "Không thể lưu danh mục. Vui lòng thử lại.");
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(string id)
    {
        var category = await _categoryService.GetByIdAsync(id);
        if (category == null)
            return NotFound();

        try
        {
            var updated = await _categoryService.SetActiveAsync(id, !category.IsActive);
            if (!updated)
                return NotFound();

            TempData["Success"] = category.IsActive
                ? "Đã ẩn danh mục khỏi website."
                : "Đã hiển thị danh mục trên website.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể đổi trạng thái danh mục {CategoryId}.", id);
            TempData["Error"] = "Không thể cập nhật trạng thái danh mục. Vui lòng thử lại.";
            return RedirectToAction(nameof(Index));
        }
    }

    private async Task<bool> HasDuplicateAsync(
        string name,
        string slug,
        string? excludedId)
    {
        var categories = await _categoryService.GetAllAsync();
        return categories.Any(category =>
            !string.Equals(category.Id, excludedId, StringComparison.Ordinal) &&
            (string.Equals(category.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(category.Slug?.Trim(), slug, StringComparison.OrdinalIgnoreCase)));
    }

    private static string CreateSlug(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD);
        var slug = new StringBuilder(normalized.Length);
        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
                continue;

            var current = character is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(character);
            if (char.IsLetterOrDigit(current))
            {
                slug.Append(current);
            }
            else if (slug.Length > 0 && slug[slug.Length - 1] != '-')
            {
                slug.Append('-');
            }
        }

        return Regex.Replace(slug.ToString().Trim('-'), "-{2,}", "-");
    }
}
