
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Localization;
using MongoDB.Bson;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Controllers
{
    public class AccountController : Controller
    {
        private readonly AccountService _accountService;
        private readonly EmailService _emailService;
        private readonly ILogger<AccountController> _logger;
        private readonly IWebHostEnvironment _environment;
        private readonly FavoriteService _favoriteService;
        private readonly CustomerVoucherService _voucherService;
        private readonly VoucherService _catalogVoucherService;
        private readonly CartService _cartService;
        private readonly BookService _bookService;
        private readonly MembershipService _membershipService;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public AccountController(
            AccountService accountService,
            EmailService emailService,
            ILogger<AccountController> logger,
            IWebHostEnvironment environment,
            FavoriteService favoriteService,
            CustomerVoucherService voucherService,
            VoucherService catalogVoucherService,
            CartService cartService,
            BookService bookService,
            MembershipService membershipService,
            IStringLocalizer<SharedResource> localizer)
        {
            _accountService = accountService;
            _emailService = emailService;
            _logger = logger;
            _environment = environment;
            _favoriteService = favoriteService;
            _voucherService = voucherService;
            _catalogVoucherService = catalogVoucherService;
            _cartService = cartService;
            _bookService = bookService;
            _membershipService = membershipService;
            _localizer = localizer;
        }

        // ĐĂNG NHẬP
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            return View(new LoginViewModel
            {
                ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _accountService.GetByEmailOrPhoneAsync(
                model.EmailOrPhone
            );

            if (user == null ||
                !await _accountService.VerifyPasswordAsync(user, model.Password))
            {
                ModelState.AddModelError(
                    string.Empty,
                    _localizer["Account.LoginInvalid"]
                );

                return View(model);
            }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id ?? ""),
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.Role)
            };

            var identity = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults.AuthenticationScheme
            );

            var principal = new ClaimsPrincipal(identity);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = model.RememberMe,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddDays(
                        model.RememberMe ? 30 : 1
                    )
                }
            );

            // Chuyển hướng theo quyền tài khoản
if (string.Equals(
    user.Role,
    "Admin",
    StringComparison.OrdinalIgnoreCase))
{
    return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
}

if (Url.IsLocalUrl(model.ReturnUrl))
    return LocalRedirect(model.ReturnUrl!);

return RedirectToAction("Index", "Home");
        }

        // ĐĂNG KÝ
        [HttpGet]
        public IActionResult Register()
        {
            return View(new RegisterViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!model.AgreeToTerms)
            {
                ModelState.AddModelError(
                    nameof(model.AgreeToTerms),
                    _localizer["Account.TermsRequired"]
                );
            }

            if (!ModelState.IsValid)
                return View(model);

            var user = new User
            {
                FullName = model.FullName,
                Email = model.Email,
                Phone = model.Phone,
                Role = "Customer"
            };

            var registered = await _accountService.RegisterAsync(
                user,
                model.Password
            );

            if (!registered)
            {
                ModelState.AddModelError(
                    nameof(model.Email),
                    _localizer["Account.EmailAlreadyUsed"]
                );

                return View(model);
            }

            TempData["AccountMessage"] =
                _localizer["Account.RegisterSuccess"].Value;

            return RedirectToAction(nameof(Login));
        }

        // ĐĂNG XUẤT
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(
                CookieAuthenticationDefaults.AuthenticationScheme
            );

            return RedirectToAction("Index", "Home");
        }

        // QUÊN MẬT KHẨU
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View(new ForgotPasswordViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(
            ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                var user = await _accountService.GetByEmailAsync(model.Email);

                if (user != null)
                {
                    // Tạo token ngẫu nhiên an toàn
                    var tokenBytes = RandomNumberGenerator.GetBytes(32);
                    var token = WebEncoders.Base64UrlEncode(tokenBytes);

                    // Chỉ lưu mã băm của token vào MongoDB
                    var tokenHash = Convert.ToHexString(
                        SHA256.HashData(tokenBytes)
                    );

                    var expiry = DateTime.UtcNow.AddMinutes(30);

                    var saved = await _accountService.SavePasswordResetTokenAsync(
                        user.Email,
                        tokenHash,
                        expiry
                    );

                    if (saved)
                    {
                        var resetUrl = Url.Action(
                            nameof(ResetPassword),
                            "Account",
                            new
                            {
                                email = user.Email,
                                token = token
                            },
                            Request.Scheme
                        );

                        if (!string.IsNullOrWhiteSpace(resetUrl))
                        {
                            await _emailService.SendPasswordResetEmailAsync(
                                user.Email,
                                resetUrl
                            );
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Không thể xử lý yêu cầu khôi phục mật khẩu."
                );
            }

            TempData["ForgotPasswordMessage"] =
                _localizer["Account.ForgotPasswordNotice"].Value;

            return RedirectToAction(nameof(ForgotPassword));
        }

        // TRANG ĐẶT LẠI MẬT KHẨU
        [HttpGet]
        public IActionResult ResetPassword(string email, string token)
        {
            if (string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(token))
            {
                return BadRequest(_localizer["Account.ResetLinkInvalid"].Value);
            }

            return View(new ResetPasswordViewModel
            {
                Email = email,
                Token = token
            });
        }

        // XỬ LÝ ĐẶT LẠI MẬT KHẨU
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(
            ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                byte[] tokenBytes;

                try
                {
                    tokenBytes = WebEncoders.Base64UrlDecode(model.Token);
                }
                catch (FormatException)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        _localizer["Account.ResetLinkInvalid"]
                    );

                    return View(model);
                }

                var tokenHash = Convert.ToHexString(
                    SHA256.HashData(tokenBytes)
                );

                var success = await _accountService.ResetPasswordAsync(
                    model.Email,
                    tokenHash,
                    model.Password
                );

                if (!success)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        _localizer["Account.ResetLinkExpired"]
                    );

                    return View(model);
                }

                TempData["AccountMessage"] =
                    _localizer["Account.ResetPasswordSuccess"].Value;

                return RedirectToAction(nameof(Login));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi đặt lại mật khẩu.");

                ModelState.AddModelError(
                    string.Empty,
                    _localizer["Common.Error"]
                );

                return View(model);
            }
        }

// TRANG HỒ SƠ CÁ NHÂN
[Authorize]
[HttpGet]
public async Task<IActionResult> Profile()
{
    var user = await GetCurrentUserAsync();
    if (user == null)
        return Challenge();

    var model = new ProfileViewModel
    {
        Id = user.Id,
        FullName = user.FullName,
        Email = user.Email,
        Phone = user.Phone,
        Gender = user.Gender,
        DateOfBirth = user.DateOfBirth,
        AvatarUrl = user.AvatarUrl
    };

    await PopulateProfileMembershipAsync(user, model);
    SetAccountLayout(user, "Profile");
    return View(model);
}

// CẬP NHẬT HỒ SƠ CÁ NHÂN
[Authorize]
[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> Profile(ProfileViewModel model)
{
    var user = await GetCurrentUserAsync();
    if (user == null || string.IsNullOrWhiteSpace(user.Id))
        return Challenge();

    model.Id = user.Id;
    model.Email = user.Email;
    model.AvatarUrl = user.AvatarUrl;
    ModelState.Remove(nameof(model.Id));
    ModelState.Remove(nameof(model.Email));
    ModelState.Remove(nameof(model.AvatarUrl));
    await PopulateProfileMembershipAsync(user, model);
    SetAccountLayout(user, "Profile");

    if (!string.IsNullOrEmpty(model.Gender) &&
        model.Gender is not ("Nam" or "Nữ" or "Khác"))
    {
        ModelState.AddModelError(nameof(model.Gender), _localizer["Account.InvalidGender"]);
    }

    if (!ModelState.IsValid)
        return View(model);

    if (model.DateOfBirth.HasValue &&
        model.DateOfBirth.Value.Date > DateTime.UtcNow.Date)
    {
        ModelState.AddModelError(
            nameof(model.DateOfBirth),
            _localizer["Account.BirthDateInFuture"]
        );

        return View(model);
    }

    try
    {
        var success = await _accountService.UpdateProfileAsync(
            user.Id,
            model.FullName,
            model.Phone,
            model.Gender,
            model.DateOfBirth);

        if (!success)
            return NotFound();
    }
    catch (Exception ex)
    {
        _logger.LogError(
            ex,
            "Không thể cập nhật hồ sơ khách hàng {UserId}.",
            user.Id);
        ModelState.AddModelError(
            string.Empty,
            _localizer["Account.ProfileSaveFailed"]);
        return View(model);
    }

    // Cập nhật tên hiển thị trong Cookie đăng nhập
    user = await _accountService.GetByIdAsync(user.Id);

    if (user != null)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id ?? ""),
            new Claim(ClaimTypes.Name, user.FullName),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role)
        };

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme
        );

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity)
        );
    }

    TempData["ProfileSuccess"] = _localizer["Account.ProfileSaveSuccess"].Value;

    return RedirectToAction(nameof(Profile));
}

private async Task PopulateProfileMembershipAsync(
    User user,
    ProfileViewModel model)
{
    if (string.IsNullOrWhiteSpace(user.Id) ||
        user.Role != "Customer")
        return;

    model.Membership = await _membershipService.GetSummaryAsync(user.Id);
    if (model.Membership.CelebrationPending)
    {
        await _membershipService.ClearCelebrationAsync(
            user.Id,
            model.Membership.CelebrationTierKey);
    }
}

[Authorize]
[HttpPost]
[ValidateAntiForgeryToken]
[RequestSizeLimit(6 * 1024 * 1024)]
public async Task<IActionResult> UpdateAvatar(IFormFile? avatarFile)
{
    var user = await GetCurrentUserAsync();
    if (user == null || string.IsNullOrWhiteSpace(user.Id))
        return Challenge();

    if (avatarFile == null)
    {
        TempData["AvatarError"] = _localizer["Account.InvalidAvatar"].Value;
        return RedirectToAction(nameof(Profile));
    }

    string? newAvatarUrl = null;
    string? savedAvatarPath = null;
    try
    {
        if (!await IsValidAvatarAsync(avatarFile))
        {
            TempData["AvatarError"] = _localizer["Account.InvalidAvatar"].Value;
            return RedirectToAction(nameof(Profile));
        }

        (newAvatarUrl, savedAvatarPath) = await SaveAvatarAsync(avatarFile);
        if (!await _accountService.UpdateAvatarAsync(user.Id, newAvatarUrl))
        {
            DeleteFileIfExists(savedAvatarPath);
            return NotFound();
        }
    }
    catch (Exception ex)
    {
        DeleteFileIfExists(savedAvatarPath);
        _logger.LogError(
            ex,
            "Không thể cập nhật ảnh đại diện cho tài khoản {UserId}.",
            user.Id);
        TempData["AvatarError"] = _localizer["Account.ProfileSaveFailed"].Value;
        return RedirectToAction(nameof(Profile));
    }

    if (!string.Equals(user.AvatarUrl, newAvatarUrl, StringComparison.Ordinal))
        DeleteManagedAvatar(user.AvatarUrl);

    TempData["AvatarSuccess"] = _localizer["Account.ProfileSaveSuccess"].Value;
    return RedirectToAction(nameof(Profile));
}

 [Authorize]
 [HttpGet]
 public async Task<IActionResult> Addresses(string? editId)
 {
     var user = await GetCurrentUserAsync();
     if (user == null)
         return Challenge();

     SetAccountLayout(user, "Addresses");
     var addresses = await _accountService.GetAddressesAsync(user.Id!);
     var model = new AddressBookViewModel { Addresses = addresses };

     if (!string.IsNullOrWhiteSpace(editId))
     {
         var address = addresses.FirstOrDefault(x => x.Id == editId);
         if (address != null)
         {
             model.Form = new CustomerAddressFormViewModel
             {
                 AddressId = address.Id,
                 RecipientName = address.RecipientName,
                 Phone = address.Phone,
                 Province = address.Province,
                 District = address.District,
                 Ward = address.Ward,
                 StreetAddress = address.StreetAddress,
                 IsDefault = address.IsDefault
             };
         }
     }

     return View(model);
 }

 [Authorize]
 [HttpPost]
 [ValidateAntiForgeryToken]
 public async Task<IActionResult> SaveAddress(AddressBookViewModel model)
 {
     var user = await GetCurrentUserAsync();
     if (user == null || string.IsNullOrWhiteSpace(user.Id))
         return Challenge();

     SetAccountLayout(user, "Addresses");
     if (model.Form == null)
     {
         model.Form = new CustomerAddressFormViewModel();
         ModelState.AddModelError(string.Empty, _localizer["Account.AddressInvalid"]);
     }

     if (ModelState.IsValid &&
         !string.IsNullOrWhiteSpace(model.Form.AddressId) &&
         !ObjectId.TryParse(model.Form.AddressId, out _))
     {
         ModelState.AddModelError(
             nameof(model.Form.AddressId),
             _localizer["Account.AddressIdInvalid"]);
     }

     if (!ModelState.IsValid)
     {
         model.Addresses = await _accountService.GetAddressesAsync(user.Id);
         return View("Addresses", model);
     }

     var address = new CustomerAddress
     {
         Id = model.Form.AddressId ?? ObjectId.GenerateNewId().ToString(),
         RecipientName = model.Form.RecipientName.Trim(),
         Phone = model.Form.Phone.Trim(),
         Province = model.Form.Province.Trim(),
         District = model.Form.District.Trim(),
         Ward = model.Form.Ward.Trim(),
         StreetAddress = model.Form.StreetAddress.Trim(),
         IsDefault = model.Form.IsDefault
     };

     var saved = await _accountService.SaveAddressAsync(user.Id, address);
     if (!saved)
     {
         TempData["AccountError"] = _localizer["Account.AddressSaveFailed"].Value;
     }
     else
     {
         TempData["AccountSuccess"] = _localizer["Account.AddressSaveSuccess"].Value;
     }

     return RedirectToAction(nameof(Addresses));
 }

 [Authorize]
 [HttpPost]
 [ValidateAntiForgeryToken]
 public async Task<IActionResult> SetDefaultAddress(string id)
 {
     var user = await GetCurrentUserAsync();
     if (user == null || string.IsNullOrWhiteSpace(user.Id))
         return Challenge();

     var updated = await _accountService.SetDefaultAddressAsync(user.Id, id);
     TempData[updated ? "AccountSuccess" : "AccountError"] = updated
         ? _localizer["Account.AddressDefaultSuccess"].Value
         : _localizer["Account.AddressNotFound"].Value;
     return RedirectToAction(nameof(Addresses));
 }

 [Authorize]
 [HttpPost]
 [ValidateAntiForgeryToken]
 public async Task<IActionResult> DeleteAddress(string id)
 {
     var user = await GetCurrentUserAsync();
     if (user == null || string.IsNullOrWhiteSpace(user.Id))
         return Challenge();

     var deleted = await _accountService.DeleteAddressAsync(user.Id, id);
     TempData[deleted ? "AccountSuccess" : "AccountError"] = deleted
         ? _localizer["Account.AddressDeleteSuccess"].Value
         : _localizer["Account.AddressNotFound"].Value;
     return RedirectToAction(nameof(Addresses));
 }

 [Authorize]
 [HttpGet]
 public async Task<IActionResult> ChangePassword()
 {
     var user = await GetCurrentUserAsync();
     if (user == null)
         return Challenge();

     SetAccountLayout(user, "Password");
     return View(new ChangePasswordViewModel());
 }

 [Authorize]
 [HttpPost]
 [ValidateAntiForgeryToken]
 public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
 {
     var user = await GetCurrentUserAsync();
     if (user == null || string.IsNullOrWhiteSpace(user.Id))
         return Challenge();

     SetAccountLayout(user, "Password");
     if (!ModelState.IsValid)
         return View(model);

     var result = await _accountService.ChangePasswordAsync(
         user.Id,
         model.CurrentPassword,
         model.NewPassword);
     if (!result.Success)
     {
         ModelState.AddModelError(
             nameof(model.CurrentPassword),
             _localizer["Account.PasswordChangeFailed"]);
         return View(model);
     }

     TempData["AccountSuccess"] = _localizer["Account.PasswordChangeSuccess"].Value;
     return RedirectToAction(nameof(ChangePassword));
 }

 [Authorize]
 [HttpGet]
 public async Task<IActionResult> Invoice()
 {
     var user = await GetCurrentUserAsync();
     if (user == null)
         return Challenge();

     SetAccountLayout(user, "Invoice");
     var invoice = user.InvoiceInformation;
     return View(new InvoiceInformationViewModel
     {
         Name = invoice?.Name ?? string.Empty,
         TaxNumber = invoice?.TaxNumber ?? string.Empty,
         Address = invoice?.Address ?? string.Empty,
         Email = invoice?.Email ?? user.Email
     });
 }

 [Authorize]
 [HttpPost]
 [ValidateAntiForgeryToken]
 public async Task<IActionResult> Invoice(InvoiceInformationViewModel model)
 {
     var user = await GetCurrentUserAsync();
     if (user == null || string.IsNullOrWhiteSpace(user.Id))
         return Challenge();

     SetAccountLayout(user, "Invoice");
     if (!ModelState.IsValid)
         return View(model);

     var saved = await _accountService.UpdateInvoiceInformationAsync(
         user.Id,
         new InvoiceInformation
         {
             Name = model.Name.Trim(),
             TaxNumber = model.TaxNumber.Trim(),
             Address = model.Address.Trim(),
             Email = model.Email.Trim()
         });

     TempData[saved ? "AccountSuccess" : "AccountError"] = saved
         ? _localizer["Account.InvoiceSaveSuccess"].Value
         : _localizer["Account.InvoiceSaveFailed"].Value;
     return RedirectToAction(nameof(Invoice));
 }

 [Authorize]
 [HttpGet]
 public async Task<IActionResult> Vouchers()
 {
     var user = await GetCurrentUserAsync();
     if (user == null || string.IsNullOrWhiteSpace(user.Id))
         return Challenge();

     SetAccountLayout(user, "Vouchers");
     var cart = await _cartService.GetCartAsync(user.Id);
     decimal cartTotal = 0;
     foreach (var item in cart.Items)
     {
         var book = await _bookService.GetByIdAsync(item.BookId);
         if (book is { IsActive: true } && item.Quantity > 0)
             cartTotal += book.Price * item.Quantity;
     }

     var vouchers = await _voucherService.GetByUserIdAsync(user.Id);
     var linkedVouchers = await _catalogVoucherService.GetByIdsAsync(
         vouchers
             .Where(voucher => !string.IsNullOrWhiteSpace(voucher.VoucherId))
             .Select(voucher => voucher.VoucherId!));
     var linkedById = linkedVouchers
         .Where(voucher => voucher.Id != null)
         .ToDictionary(voucher => voucher.Id!, StringComparer.Ordinal);
     var model = new VoucherWalletViewModel { CartTotal = cartTotal };
     var now = DateTime.UtcNow;

     foreach (var voucher in vouchers)
     {
         var hasCurrentVoucher = false;
         if (voucher.VoucherId != null)
         {
             if (linkedById.TryGetValue(voucher.VoucherId, out var currentVoucher))
             {
                 hasCurrentVoucher = true;
                 voucher.Code = currentVoucher.Code;
                 voucher.Title = currentVoucher.Name;
                 voucher.Description = currentVoucher.Description;
                 voucher.DiscountType = currentVoucher.DiscountType == "Percentage"
                     ? "Percent"
                     : currentVoucher.DiscountType == "FixedAmount"
                         ? "Amount"
                         : currentVoucher.DiscountType;
                 voucher.DiscountValue = currentVoucher.DiscountValue;
                 voucher.MinimumOrderAmount = currentVoucher.MinimumOrderAmount;
                 voucher.MaximumDiscountAmount = currentVoucher.MaximumDiscountAmount;
                 voucher.StartsAt = currentVoucher.StartsAtUtc;
                 voucher.ExpiresAt = currentVoucher.EndsAtUtc;
                 voucher.IsActive = currentVoucher.IsActive;
                 voucher.BannerImage = currentVoucher.BannerImage;
             }
             else
             {
                 voucher.IsActive = false;
             }
         }

         var isUsed = voucher.RedeemedAt.HasValue;
         var isExpired = !voucher.IsActive ||
                         (voucher.ExpiresAt.HasValue && voucher.ExpiresAt <= now);
         var isNotStarted = voucher.StartsAt.HasValue &&
                            voucher.StartsAt > now;
         var category = isUsed ? "used" : isExpired ? "expired" : "available";
         var validDiscount = voucher.DiscountValue > 0 &&
             (voucher.DiscountType is "Amount" or "FixedAmount" ||
              (voucher.DiscountType is "Percent" or "Percentage" &&
               voucher.DiscountValue <= 100));
         var canApply = category == "available" &&
                        hasCurrentVoucher &&
                        !isNotStarted &&
                        validDiscount &&
                        cartTotal >= voucher.MinimumOrderAmount;
         var message = isUsed
             ? "Voucher đã được sử dụng."
             : isExpired
                 ? "Voucher đã hết hạn hoặc không còn hiệu lực."
                 : isNotStarted
                     ? "Voucher chưa đến thời gian sử dụng."
                     : !hasCurrentVoucher
                         ? "Mã không còn trong kho voucher hiện hành nên không thể áp dụng."
                 : !validDiscount
                     ? "Thông tin mức giảm của voucher không hợp lệ."
                     : cartTotal < voucher.MinimumOrderAmount
                         ? $"Cần thêm {(voucher.MinimumOrderAmount - cartTotal).ToString("N0")} đ vào giỏ hàng."
                         : "Đủ điều kiện theo giá trị giỏ hàng hiện tại.";

         model.Vouchers.Add(new VoucherWalletEntryViewModel
         {
             Voucher = voucher,
             Category = category,
             CanApplyToCart = canApply,
             EligibilityMessage = message
         });
     }

     return View(model);
 }

 [Authorize]
 [HttpGet]
 public async Task<IActionResult> Favorites()
 {
     var user = await GetCurrentUserAsync();
     if (user == null || string.IsNullOrWhiteSpace(user.Id))
         return Challenge();

     SetAccountLayout(user, "Favorites");
     var favorites = await _favoriteService.GetByUserIdAsync(user.Id);
     var model = new FavoriteBooksViewModel();
     foreach (var favorite in favorites)
     {
         var book = await _bookService.GetByIdAsync(favorite.BookId);
         if (book != null)
         {
             model.Books.Add(new FavoriteBookEntryViewModel
             {
                 Book = book,
                 AddedAt = favorite.CreatedAt
             });
         }
     }

     return View(model);
 }

 [HttpPost]
 [ValidateAntiForgeryToken]
 public async Task<IActionResult> AddFavorite(string bookId, string? returnUrl)
 {
     if (User.Identity?.IsAuthenticated != true)
     {
         var safeReturnUrl = !string.IsNullOrWhiteSpace(returnUrl) &&
                             Url.IsLocalUrl(returnUrl)
             ? returnUrl
             : Url.Action(nameof(Favorites), "Account") ?? "/Account/Favorites";
         return RedirectToAction(nameof(Login), new { returnUrl = safeReturnUrl });
     }

     var user = await GetCurrentUserAsync();
     if (user == null || string.IsNullOrWhiteSpace(user.Id))
         return Challenge();

     var result = await _favoriteService.AddAsync(user.Id, bookId);
     TempData[result.Success ? "AccountSuccess" : "AccountError"] = result.Message;
     if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
         return LocalRedirect(returnUrl);
     return RedirectToAction(nameof(Favorites));
 }

 [Authorize]
 [HttpPost]
 [ValidateAntiForgeryToken]
 public async Task<IActionResult> RemoveFavorite(string bookId)
 {
     var user = await GetCurrentUserAsync();
     if (user == null || string.IsNullOrWhiteSpace(user.Id))
         return Challenge();

     var removed = await _favoriteService.RemoveAsync(user.Id, bookId);
     TempData[removed ? "AccountSuccess" : "AccountError"] = removed
         ? "Đã xóa sách khỏi danh sách yêu thích."
         : "Không tìm thấy sách yêu thích trong tài khoản.";
     return RedirectToAction(nameof(Favorites));
 }

 [Authorize]
 [HttpPost]
 [ValidateAntiForgeryToken]
 public async Task<IActionResult> AddFavoriteToCart(string bookId)
 {
     var user = await GetCurrentUserAsync();
     if (user == null || string.IsNullOrWhiteSpace(user.Id))
         return Challenge();

     var result = await _cartService.AddItemAsync(user.Id, bookId);
     TempData[result.Success ? "AccountSuccess" : "AccountError"] = result.Message;
     return RedirectToAction(nameof(Favorites));
 }

 private async Task<User?> GetCurrentUserAsync()
 {
     var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
     if (string.IsNullOrWhiteSpace(userId) || !ObjectId.TryParse(userId, out _))
         return null;

     return await _accountService.GetByIdAsync(userId);
 }

 private void SetAccountLayout(User user, string activeSection)
 {
     ViewBag.AccountName = user.FullName;
     ViewBag.AccountAvatarUrl = user.AvatarUrl;
     ViewBag.ActiveAccountSection = activeSection;
 }

 private static readonly IReadOnlyDictionary<string, string> AvatarTypes =
     new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
     {
         [".jpg"] = "image/jpeg",
         [".jpeg"] = "image/jpeg",
         [".png"] = "image/png",
         [".webp"] = "image/webp"
     };

 private static async Task<bool> IsValidAvatarAsync(IFormFile file)
 {
     const long maxFileSize = 5 * 1024 * 1024;
     if (file.Length <= 0 ||
         file.Length > maxFileSize ||
         !AvatarTypes.TryGetValue(
             Path.GetExtension(file.FileName),
             out var expectedMime) ||
         !string.Equals(file.ContentType, expectedMime, StringComparison.OrdinalIgnoreCase))
     {
         return false;
     }

     var header = new byte[12];
     await using var stream = file.OpenReadStream();
     var read = 0;
     while (read < header.Length)
     {
         var count = await stream.ReadAsync(header.AsMemory(read));
         if (count == 0)
             break;
         read += count;
     }
     var extension = Path.GetExtension(file.FileName);

     return extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
         ? read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF
         : extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
             ? read >= 8 &&
               header.AsSpan(0, 8).SequenceEqual(
                   new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })
             : read >= 12 &&
               header.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
               header.AsSpan(8, 4).SequenceEqual("WEBP"u8);
 }

 private async Task<(string Url, string Path)> SaveAvatarAsync(IFormFile file)
 {
     if (string.IsNullOrWhiteSpace(_environment.WebRootPath))
         throw new InvalidOperationException("WebRootPath is not configured.");

     var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
     var directory = Path.Combine(_environment.WebRootPath, "uploads", "avatars");
     Directory.CreateDirectory(directory);
     var fileName = $"{Guid.NewGuid():N}{extension}";
     var path = Path.Combine(directory, fileName);
     var createdFile = false;

     try
     {
         await using var stream = new FileStream(
             path,
             FileMode.CreateNew,
             FileAccess.Write,
             FileShare.None);
         createdFile = true;
         await file.CopyToAsync(stream);
     }
     catch
     {
         if (createdFile)
             DeleteFileIfExists(path);
         throw;
     }

     return ($"/uploads/avatars/{fileName}", path);
 }

 private void DeleteManagedAvatar(string? avatarUrl)
 {
     const string managedPrefix = "/uploads/avatars/";
     if (string.IsNullOrWhiteSpace(avatarUrl) ||
         !avatarUrl.StartsWith(managedPrefix, StringComparison.Ordinal))
     {
         return;
     }

     var fileName = avatarUrl[managedPrefix.Length..];
     if (Path.GetFileName(fileName) != fileName ||
         !AvatarTypes.ContainsKey(Path.GetExtension(fileName)) ||
         !Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out _))
     {
         return;
     }

     var root = Path.GetFullPath(
         Path.Combine(_environment.WebRootPath, "uploads", "avatars"));
     var candidate = Path.GetFullPath(Path.Combine(
         _environment.WebRootPath,
         "uploads",
         "avatars",
         fileName));
     var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar)
         ? root
         : root + Path.DirectorySeparatorChar;
     if (candidate.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
     {
         DeleteFileIfExists(candidate);
     }
 }

 private void DeleteFileIfExists(string? path)
 {
     if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
         return;

     try
     {
         System.IO.File.Delete(path);
     }
     catch (Exception ex)
     {
         _logger.LogError(ex, "Không thể xóa file ảnh đại diện {AvatarPath}.", path);
     }
 }

    }
}
