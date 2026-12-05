using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace NAU_BOOKS.Web.Areas.Admin.Models;

public sealed class PaymentMethodsEditViewModel
{
    public bool CashOnDeliveryEnabled { get; set; } = true;
    public bool BankTransferEnabled { get; set; }
    public bool MoMoEnabled { get; set; }
    public bool ZaloPayEnabled { get; set; }
    public bool VietQrUseOfficialApi { get; set; } = true;

    [StringLength(100)]
    public string BankName { get; set; } = "MB Bank";

    [RegularExpression(@"^[A-Za-z0-9]{2,10}$")]
    public string BankCode { get; set; } = "MB";

    [RegularExpression(@"^\d{6}$")]
    public string BankBin { get; set; } = "970422";

    [RegularExpression(@"^[A-Za-z0-9-]{5,30}$")]
    public string BankAccountNumber { get; set; } = "9128052006";

    [StringLength(120)]
    public string BankAccountName { get; set; } = "TRAN VAN THIEN";

    [StringLength(120)]
    public string MoMoRecipientName { get; set; } = "TRAN VAN THIEN";

    [StringLength(120)]
    public string ZaloPayRecipientName { get; set; } = "TRAN VAN THIEN";

    [ValidateNever]
    public string MoMoQrImageUrl { get; set; } = string.Empty;

    [ValidateNever]
    public string ZaloPayQrImageUrl { get; set; } = string.Empty;

    public IFormFile? MoMoQrImage { get; set; }
    public IFormFile? ZaloPayQrImage { get; set; }

    [ValidateNever]
    public bool VietQrApiConfigured { get; set; }

    [ValidateNever]
    public bool MoMoMerchantConfigured { get; set; }

    [ValidateNever]
    public bool ZaloPayMerchantConfigured { get; set; }
}
