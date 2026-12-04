using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Areas.Admin.Models;

public sealed class FlashSaleEditViewModel
{
    public string? Id { get; set; }

    public long ExpectedUpdatedAtTicks { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên chương trình.")]
    [StringLength(100, ErrorMessage = "Tên chương trình tối đa 100 ký tự.")]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "Bắt đầu")]
    public DateTime StartsAtLocal { get; set; }

    [Display(Name = "Kết thúc")]
    public DateTime EndsAtLocal { get; set; }

    [Range(0, 100000, ErrorMessage = "Thứ tự hiển thị không hợp lệ.")]
    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public List<FlashSaleItemInputViewModel> Items { get; set; } = new();

    [ValidateNever]
    public List<Book> SelectedBooks { get; set; } = new();

    [ValidateNever]
    public List<Category> Categories { get; set; } = new();
}

public sealed class FlashSaleItemInputViewModel
{
    [Required]
    public string BookId { get; set; } = string.Empty;

    [Range(typeof(decimal), "0.01", "10000000000",
        ParseLimitsInInvariantCulture = true,
        ConvertValueInInvariantCulture = true,
        ErrorMessage = "Giá Flash Sale phải lớn hơn 0.")]
    [ModelBinder(BinderType = typeof(FlashSaleDecimalModelBinder))]
    public decimal FlashPrice { get; set; }

    [Range(1, 1000000, ErrorMessage = "Giới hạn phải lớn hơn 0 hoặc để trống.")]
    public int? MaximumQuantity { get; set; }

    [Range(0, 100000, ErrorMessage = "Thứ tự sản phẩm không hợp lệ.")]
    public int SortOrder { get; set; }
}

public sealed class FlashSaleDecimalModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var valueResult = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (valueResult == ValueProviderResult.None)
            return Task.CompletedTask;

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, valueResult);
        var rawValue = valueResult.FirstValue?.Trim();
        if (string.IsNullOrEmpty(rawValue))
        {
            bindingContext.ModelState.TryAddModelError(
                bindingContext.ModelName,
                "Vui lòng nhập giá Flash Sale.");
            return Task.CompletedTask;
        }

        const NumberStyles styles =
            NumberStyles.AllowLeadingSign |
            NumberStyles.AllowDecimalPoint;
        if (decimal.TryParse(
                rawValue,
                styles,
                CultureInfo.InvariantCulture,
                out var flashPrice))
        {
            bindingContext.Result = ModelBindingResult.Success(flashPrice);
            return Task.CompletedTask;
        }

        bindingContext.ModelState.TryAddModelError(
            bindingContext.ModelName,
            "Giá Flash Sale không hợp lệ. Hãy nhập số dùng dấu chấm, ví dụ 10000.50.");
        return Task.CompletedTask;
    }
}
