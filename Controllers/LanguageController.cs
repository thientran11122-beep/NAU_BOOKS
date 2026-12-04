using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace NAU_BOOKS.Web.Controllers;

public sealed class LanguageController : Controller
{
    private static readonly HashSet<string> SupportedCultures =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "vi-VN",
            "en-US",
            "zh-CN",
            "ko-KR"
        };

    private readonly IWebHostEnvironment _environment;

    public LanguageController(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SetLanguage(string culture, string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(culture) ||
            !SupportedCultures.TryGetValue(culture, out var supportedCulture))
        {
            return BadRequest();
        }

        Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(
                new RequestCulture(supportedCulture)),
            new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                HttpOnly = true,
                IsEssential = true,
                Path = "/",
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps || !_environment.IsDevelopment()
            });

        var destination = Url.IsLocalUrl(returnUrl)
            ? returnUrl!
            : Url.Action("Index", "Home") ?? "/";
        return LocalRedirect(destination);
    }
}
