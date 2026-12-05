
using NAU_BOOKS.Web;
using NAU_BOOKS.Web.Settings;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Hubs;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Localization;
using System.Globalization;

var builder = WebApplication.CreateBuilder(args);

// ==========================================
// 1. ĐĂNG KÝ MVC
// ==========================================
builder.Services.AddLocalization(options =>
    options.ResourcesPath = "Resources");
builder.Services
    .AddControllersWithViews()
    .AddViewLocalization()
    .AddDataAnnotationsLocalization(options =>
    {
        options.DataAnnotationLocalizerProvider = (_, factory) =>
            factory.Create(typeof(SharedResource));
    });
builder.Services.AddMemoryCache();

var supportedCultureNames = new[]
{
    "vi-VN",
    "en-US",
    "zh-CN",
    "ko-KR"
};
var supportedCultures = supportedCultureNames
    .Select(CultureInfo.GetCultureInfo)
    .ToList();
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture("vi-VN");
    options.SupportedCultures = supportedCultures;
    options.SupportedUICultures = supportedCultures;
    options.RequestCultureProviders = new List<IRequestCultureProvider>
    {
        new CustomRequestCultureProvider(context =>
            Task.FromResult<ProviderCultureResult?>(
                context.Request.Path.StartsWithSegments("/Admin")
                    ? new ProviderCultureResult("vi-VN")
                    : null)),
        new CookieRequestCultureProvider(),
        new AcceptLanguageHeaderRequestCultureProvider()
    };
});

// ==========================================
// 2. CẤU HÌNH XÁC THỰC COOKIE
// ==========================================
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/Login";

        options.ExpireTimeSpan = TimeSpan.FromDays(30);
        options.SlidingExpiration = true;

        options.Cookie.Name = "NAU_BOOKS.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;

        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;

        options.Cookie.SameSite = SameSiteMode.Lax;
    });

// ==========================================
// 3. CẤU HÌNH MONGODB
// ==========================================
builder.Services.Configure<MongoDbSettings>(
    builder.Configuration.GetSection("MongoDb")
);

// ==========================================
// 4. ĐĂNG KÝ MONGODB SERVICE
// ==========================================
builder.Services.AddSingleton<MongoDbService>();
builder.Services.AddSingleton<SiteSettingsService>();
builder.Services.AddSingleton<ContactMessageService>();

// ==========================================
// 5. ĐĂNG KÝ CÁC SERVICE NỘI DUNG WEBSITE
// ==========================================
builder.Services.AddSingleton<BannerService>();
builder.Services.AddSingleton<EventService>();
builder.Services.AddSingleton<ChristmasService>();
builder.Services.AddSingleton<ChristmasImageService>();
builder.Services.AddSingleton<ChristmasWheelService>();

// ==========================================
// 6. ĐĂNG KÝ CÁC SERVICE QUẢN LÝ SẢN PHẨM
// ==========================================
builder.Services.AddSingleton<BookService>();
builder.Services.AddSingleton<CategoryService>();
builder.Services.AddSingleton<FlashSaleService>();
builder.Services.AddHttpClient(nameof(VietQrPaymentService), client =>
    client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient();
builder.Services.AddSingleton<VietQrPaymentService>();
builder.Services.AddSingleton<ZaloPayPaymentService>();
builder.Services.AddSingleton<MoMoPaymentService>();
builder.Services.AddSingleton<OrderPaymentService>();

// ==========================================
// 7. ĐĂNG KÝ TÀI KHOẢN VÀ BẢO MẬT
// ==========================================
builder.Services.AddSingleton<PasswordHasher<User>>();
builder.Services.AddSingleton<AccountService>();
builder.Services.AddSingleton<FavoriteService>();
builder.Services.AddSingleton<CustomerVoucherService>();
builder.Services.AddSingleton<VoucherService>();
builder.Services.AddSingleton<MembershipService>();
builder.Services.AddSingleton<BookReviewService>();

// ==========================================
// 8. ĐĂNG KÝ GIỎ HÀNG VÀ ĐƠN HÀNG
// ==========================================
builder.Services.AddSingleton<CartService>();
builder.Services.AddSingleton<OrderService>();
builder.Services.AddSingleton<BestSellerService>();

// ==========================================
// 9. ĐĂNG KÝ HỆ THỐNG THÔNG BÁO
// ==========================================
builder.Services.AddSingleton<NotificationService>();

// ==========================================
// 10. ĐĂNG KÝ EMAIL GMAIL SMTP
// ==========================================
builder.Services.Configure<EmailSettings>(
    builder.Configuration.GetSection("EmailSettings")
);

builder.Services.AddTransient<EmailService>();

// ==========================================
// 11. ĐĂNG KÝ HỆ THỐNG LIVE CHAT
// ==========================================
builder.Services.AddSingleton<ChatService>();

// SignalR hỗ trợ gửi và nhận tin nhắn thời gian thực
builder.Services.AddSignalR();

// ==========================================
// 12. KHỞI TẠO ỨNG DỤNG
// ==========================================
var app = builder.Build();

// ==========================================
// 13. HTTP PIPELINE
// ==========================================
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRequestLocalization();

app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();

app.UseAuthorization();

app.Use(async (context, next) =>
{
    var settingsService = context.RequestServices
        .GetRequiredService<SiteSettingsService>();
    var siteSettings = await settingsService.GetAsync(
        context.RequestAborted
    );

    var isAdminPath = context.Request.Path.StartsWithSegments("/Admin");
    var isLoginPath = context.Request.Path.StartsWithSegments(
        "/Account/Login"
    );
    var isLogoutPath = context.Request.Path.StartsWithSegments(
        "/Account/Logout"
    );

    if (siteSettings?.MaintenanceMode == true &&
        !isAdminPath &&
        !isLoginPath &&
        !isLogoutPath &&
        context.User.IsInRole("Admin") != true)
    {
        var localizer = context.RequestServices
            .GetRequiredService<IStringLocalizer<SharedResource>>();
        var websiteName = System.Text.Encodings.Web.HtmlEncoder.Default
            .Encode(string.IsNullOrWhiteSpace(siteSettings.WebsiteName)
                ? "NAU BOOKS"
                : siteSettings.WebsiteName);
        var language = System.Text.Encodings.Web.HtmlEncoder.Default
            .Encode(CultureInfo.CurrentUICulture.Name);
        var maintenanceTitle = System.Text.Encodings.Web.HtmlEncoder.Default
            .Encode(localizer["Maintenance.Title"].Value);
        var maintenanceMessage = System.Text.Encodings.Web.HtmlEncoder.Default
            .Encode(localizer["Maintenance.Message"].Value);

        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.WriteAsync(
            "<!doctype html><html lang=\"" + language + "\"><head><meta charset=\"utf-8\">" +
            "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">" +
            "<title>" + maintenanceTitle + " - " + websiteName + "</title>" +
            "<style>body{margin:0;min-height:100vh;display:grid;place-items:center;" +
            "font:16px Arial,sans-serif;background:#f7f7f8;color:#24242a}" +
            "main{max-width:560px;margin:24px;padding:42px;border-radius:16px;" +
            "background:white;box-shadow:0 12px 40px #1a1b2514;text-align:center}" +
            "h1{color:#c90024}p{line-height:1.7;color:#686b74}</style></head>" +
            "<body><main><h1>" + websiteName + "</h1><h2>" + maintenanceTitle + "</h2>" +
            "<p>" + maintenanceMessage + "</p>" +
            "</main></body></html>",
            context.RequestAborted
        );
        return;
    }

    await next();
});

// ==========================================
// 14. ROUTE SIGNALR LIVE CHAT
// ==========================================
app.MapHub<ChatHub>("/chatHub");

// ==========================================
// 15. ROUTE ADMIN
// ==========================================
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}"
);

// ==========================================
// 16. ROUTE WEBSITE
// ==========================================
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}"
);

// ==========================================
// 17. CHẠY WEBSITE
// ==========================================
app.Run();
