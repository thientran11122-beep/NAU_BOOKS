using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Areas.Admin.Models;

public sealed class VoucherEditViewModel
{
    public string? Id { get; set; }
    public long ExpectedUpdatedAtTicks { get; set; }

    [Required, StringLength(50, MinimumLength = 3)]
    [RegularExpression(@"^[A-Za-z0-9][A-Za-z0-9_-]{2,49}$")]
    public string Code { get; set; } = string.Empty;

    [Required, StringLength(120)]
    public string Name { get; set; } = string.Empty;

    [StringLength(1000)]
    public string Description { get; set; } = string.Empty;

    [Required]
    public string DiscountType { get; set; } = "Percentage";

    [ModelBinder(BinderType = typeof(VoucherDecimalModelBinder))]
    [Range(typeof(decimal), "0.01", "1000000000",
        ParseLimitsInInvariantCulture = true,
        ConvertValueInInvariantCulture = true,
        ErrorMessage = "Giá trị giảm phải từ 0,01 đến 1.000.000.000.")]
    public decimal DiscountValue { get; set; }

    [ModelBinder(BinderType = typeof(VoucherDecimalModelBinder))]
    [Range(typeof(decimal), "0", "1000000000",
        ParseLimitsInInvariantCulture = true,
        ConvertValueInInvariantCulture = true,
        ErrorMessage = "Đơn hàng tối thiểu phải từ 0 đến 1.000.000.000.")]
    public decimal MinimumOrderAmount { get; set; }

    [ModelBinder(BinderType = typeof(VoucherDecimalModelBinder))]
    [Range(typeof(decimal), "0", "1000000000",
        ParseLimitsInInvariantCulture = true,
        ConvertValueInInvariantCulture = true,
        ErrorMessage = "Mức giảm tối đa phải từ 0 đến 1.000.000.000.")]
    public decimal? MaximumDiscountAmount { get; set; }

    [Required]
    public DateTime StartsAtLocal { get; set; }

    [Required]
    public DateTime EndsAtLocal { get; set; }

    [Range(1, int.MaxValue)]
    public int? UsageLimit { get; set; }

    [Range(1, int.MaxValue)]
    public int PerUserLimit { get; set; } = 1;

    public bool IsActive { get; set; } = true;
    public bool IsPublic { get; set; } = true;

    [Required]
    public string DisplayGroup { get; set; } = "Storewide";

    public List<string> ApplicableCategories { get; set; } = new();
    public List<string> ApplicableBookIds { get; set; } = new();
    public List<string> ExcludedBookIds { get; set; } = new();
    public List<string> ApplicableUserIds { get; set; } = new();

    [StringLength(500)]
    public string? BannerImage { get; set; }

    [Range(0, int.MaxValue)]
    public int DisplayOrder { get; set; }

    public List<SelectListItem> CategoryOptions { get; set; } = new();
    public List<SelectListItem> BookOptions { get; set; } = new();
    public List<SelectListItem> CustomerOptions { get; set; } = new();
}

public sealed class VoucherAdminListEntry
{
    public Voucher Voucher { get; set; } = new();
    public decimal TotalDiscountAmount { get; set; }
}

public sealed class VoucherAdminDetailsViewModel
{
    public Voucher Voucher { get; set; } = new();
    public List<Order> Orders { get; set; } = new();
    public decimal TotalDiscountAmount => Orders.Sum(order => order.VoucherDiscountAmount);
}

public sealed class VoucherDecimalModelBinder : IModelBinder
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
            bindingContext.Result = ModelBindingResult.Success(
                Nullable.GetUnderlyingType(bindingContext.ModelType) == typeof(decimal)
                    ? null
                    : 0m);
            return Task.CompletedTask;
        }

        const NumberStyles styles =
            NumberStyles.AllowLeadingSign |
            NumberStyles.AllowDecimalPoint;
        if (decimal.TryParse(
                rawValue,
                styles,
                CultureInfo.InvariantCulture,
                out var amount))
        {
            bindingContext.Result = ModelBindingResult.Success(amount);
            return Task.CompletedTask;
        }

        bindingContext.ModelState.TryAddModelError(
            bindingContext.ModelName,
            "Vui lòng nhập số hợp lệ và dùng dấu chấm cho phần thập phân, ví dụ 100.25.");
        return Task.CompletedTask;
    }
}
