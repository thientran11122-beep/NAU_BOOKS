using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.ViewComponents;

public sealed class CategorySidebarViewComponent : ViewComponent
{
    private readonly CategoryService _categoryService;
    private readonly ILogger<CategorySidebarViewComponent> _logger;

    public CategorySidebarViewComponent(
        CategoryService categoryService,
        ILogger<CategorySidebarViewComponent> logger)
    {
        _categoryService = categoryService;
        _logger = logger;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        try
        {
            return View(await _categoryService.GetActiveAsync());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể tải danh mục cho menu điều hướng.");
            return View(Array.Empty<Category>());
        }
    }
}
