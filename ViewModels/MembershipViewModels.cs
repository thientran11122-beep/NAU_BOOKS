using System.ComponentModel.DataAnnotations;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels;

public sealed class MembershipSummaryViewModel
{
    public string TierKey { get; set; } = "bronze";
    public string TierName { get; set; } = "Đồng";
    public string BadgeImage { get; set; } = "/images/membership/bronze.svg";
    public int CompletedOrderCount { get; set; }
    public DateTime? AchievedAtUtc { get; set; }
    public int? OrdersToNextTier { get; set; }
    public string? NextTierName { get; set; }
    public int ProgressPercent { get; set; }
    public List<MembershipBenefit> Benefits { get; set; } = new();
    public bool CelebrationPending { get; set; }
    public string? CelebrationTierKey { get; set; }
}

public sealed class MembershipAdminConfigurationViewModel
{
    public bool AllowDowngradeOnInvalidatedOrders { get; set; } = true;
    public string? BirthdayVoucherTemplateId { get; set; }
    public List<MembershipTierEditViewModel> Tiers { get; set; } = new();
    public List<MembershipVoucherOptionViewModel> AvailableVouchers { get; set; } = new();
    public Dictionary<string, long> CustomerCounts { get; set; } = new();
}

public sealed class MembershipTierEditViewModel
{
    [Required]
    public string Key { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nhập tên hạng.")]
    [StringLength(60)]
    public string Name { get; set; } = string.Empty;

    [Range(0, 1000000, ErrorMessage = "Số đơn tối thiểu phải từ 0 trở lên.")]
    public int MinimumOrders { get; set; }

    [Range(0, 1000000, ErrorMessage = "Số đơn tối đa phải từ 0 trở lên.")]
    public int? MaximumOrders { get; set; }

    [Required]
    public string BadgeImage { get; set; } = string.Empty;

    public string? VoucherTemplateId { get; set; }
    public List<MembershipBenefitEditViewModel> Benefits { get; set; } = new();
}

public sealed class MembershipBenefitEditViewModel
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}

public sealed class MembershipVoucherOptionViewModel
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}

public sealed class MembershipCustomerRowViewModel
{
    public string CustomerId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public int CompletedOrderCount { get; set; }
    public string TierName { get; set; } = string.Empty;
    public string BadgeImage { get; set; } = string.Empty;
    public DateTime? AchievedAtUtc { get; set; }
}

public sealed class MembershipCustomersViewModel
{
    public string TierKey { get; set; } = string.Empty;
    public string TierName { get; set; } = string.Empty;
    public string BadgeImage { get; set; } = string.Empty;
    public List<MembershipCustomerRowViewModel> Customers { get; set; } = new();
}
