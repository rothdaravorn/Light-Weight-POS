using System.Globalization;
using System.Text.Json.Serialization;
using LightWeightPOS.Application.Catalog;
using LightWeightPOS.Application.Categories;
using LightWeightPOS.Application.Checkout;
using LightWeightPOS.Application.Inventory;
using LightWeightPOS.Application.Payments;
using LightWeightPOS.Application.Products;
using LightWeightPOS.Application.Reports;
using LightWeightPOS.Application.Sales;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Authorization;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Infrastructure.Data;
using LightWeightPOS.Infrastructure.Identity;
using LightWeightPOS.Infrastructure.Options;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StoreOptions = LightWeightPOS.Infrastructure.Options.StoreOptions;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Configuration
// ---------------------------------------------------------------------------
builder.Services.Configure<StoreOptions>(builder.Configuration.GetSection(StoreOptions.SectionName));
builder.Services.Configure<SeedOptions>(builder.Configuration.GetSection(SeedOptions.SectionName));

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is not configured. Set it in appsettings.Development.json, " +
        "user-secrets, or an environment variable before starting the app.");
}

var storeTimeZoneId = builder.Configuration[$"{StoreOptions.SectionName}:TimeZoneId"] ?? "Asia/Phnom_Penh";
if (!LightWeightPOS.Application.Common.TimeZoneHelper.IsValidTimeZone(storeTimeZoneId))
{
    // Failing fast beats silently reporting sales on the wrong business day.
    throw new InvalidOperationException(
        $"Store:TimeZoneId '{storeTimeZoneId}' is not a valid time zone on this machine. " +
        "Use an IANA id such as Asia/Phnom_Penh (Windows also accepts its own ids).");
}

// ---------------------------------------------------------------------------
// Persistence
// ---------------------------------------------------------------------------
var useInMemory = string.Equals(builder.Configuration["Database:Provider"], "InMemory", StringComparison.OrdinalIgnoreCase);
if (useInMemory)
{
    builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase("BoreyMartPosDev"));
}
else
{
    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseSqlServer(connectionString, sqlServer =>
        {
            sqlServer.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
            sqlServer.CommandTimeout(30);
        }));
}

// ---------------------------------------------------------------------------
// Identity: roles, lockout, strong passwords and cookie hardening
// ---------------------------------------------------------------------------
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 10;
        options.Password.RequiredUniqueChars = 4;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireDigit = true;
        options.Password.RequireNonAlphanumeric = true;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);

        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedAccount = false;
        options.SignIn.RequireConfirmedEmail = false;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddClaimsPrincipalFactory<ApplicationUserClaimsPrincipalFactory>()
    .AddDefaultTokenProviders();

builder.Services.AddSingleton<LightWeightPOS.Application.Security.SecurityPolicyStore>();
builder.Services.AddSingleton<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Identity.IdentityOptions>, LightWeightPOS.Application.Security.DynamicIdentityOptions>();

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    // Disabling or changing a team member's role takes effect for open sessions within two minutes.
    options.ValidationInterval = TimeSpan.FromMinutes(2);
});

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "BoreyMart.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; // Always HTTPS in production via UseHttpsRedirection + UseHsts.
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.ReturnUrlParameter = "returnUrl";

    // Cookie forms redirect to pages; API calls get machine-readable 401/403 problems.
    options.Events = new CookieAuthenticationEvents
    {
        OnRedirectToLogin = async context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title = "Sign in required.",
                    Detail = "Your session has ended. Sign in again to continue."
                }, options: null, contentType: "application/problem+json");
                return;
            }

            context.Response.Redirect(context.RedirectUri);
        },
        OnRedirectToAccessDenied = async context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Access denied.",
                    Detail = "Your role does not allow this action."
                }, options: null, contentType: "application/problem+json");
                return;
            }

            context.Response.Redirect(context.RedirectUri);
        }
    };
});

// ---------------------------------------------------------------------------
// MVC, antiforgery and JSON
// ---------------------------------------------------------------------------
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
    options.Cookie.Name = "BoreyMart.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

builder.Services
    .AddControllersWithViews(options =>
    {
        // Every unsafe HTTP method is protected, including JSON checkout endpoints.
        options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddAuthorization();

// Keep number input parsing and formatting culture-invariant (dot decimal separator, ISO dates).
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    var invariant = CultureInfo.InvariantCulture;
    options.DefaultRequestCulture = new RequestCulture(invariant);
    options.SupportedCultures = [invariant];
    options.SupportedUICultures = [invariant];
});

// ---------------------------------------------------------------------------
// Application services and extension points
// ---------------------------------------------------------------------------
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddScoped<StoreSettingsService>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<CheckoutService>();
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<InventoryService>();
builder.Services.AddScoped<SalesService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<LightWeightPOS.Application.Audit.AuditService>();
builder.Services.AddScoped<LightWeightPOS.Application.Branches.BranchService>();
builder.Services.AddScoped<LightWeightPOS.Application.Products.ProductImageService>();
builder.Services.AddScoped<LightWeightPOS.Application.Settings.StoreLogoService>();
builder.Services.AddMemoryCache(); // CAPTCHA challenge cache
builder.Services.AddSingleton<LightWeightPOS.Application.Security.ICaptchaService, LightWeightPOS.Application.Security.CaptchaService>();

builder.Services.AddSingleton<IQrCodeRenderer, QRCoderRenderer>();
// Replace this registration with a real gateway implementation when a card acquirer is connected.
builder.Services.AddSingleton<ICardPaymentGateway, ManualCardTerminalGateway>();
if (useInMemory)
{
    builder.Services.AddSingleton<ITransactionCoordinator, InMemoryTransactionCoordinator>();
    builder.Services.AddSingleton<IReceiptNumberGenerator, InMemoryReceiptNumberGenerator>();
}
else
{
    builder.Services.AddScoped<ITransactionCoordinator, SqlServerTransactionCoordinator>();
    builder.Services.AddScoped<IReceiptNumberGenerator, SqlReceiptNumberGenerator>();
}

var app = builder.Build();

// ---------------------------------------------------------------------------
// Migrations / seeding controlled by configuration (off by default in Production)
// ---------------------------------------------------------------------------
if (builder.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var migrationScope = app.Services.CreateScope();
    var db = migrationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    if (useInMemory)
    {
        await db.Database.EnsureCreatedAsync();
    }
    else
    {
        await db.Database.MigrateAsync();
    }
    app.Logger.LogInformation("Database migrations applied.");
}

if (builder.Configuration.GetValue<bool>("Database:SeedOnStartup"))
{
    await DbInitializer.SeedAsync(app.Services);
}

// ---------------------------------------------------------------------------
// HTTP pipeline
// ---------------------------------------------------------------------------
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Defensive headers on every response, including errors and static assets.
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "same-origin";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
    headers["Cross-Origin-Opener-Policy"] = "same-origin";
    headers["Content-Security-Policy"] =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data:; " +
        "font-src 'self'; " +
        "connect-src 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'";
    await next();
});

// API clients receive empty/JSON status responses; browser pages get a friendly status page.
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api"),
    branch => branch.UseStatusCodePagesWithReExecute("/Home/StatusCode/{0}"));

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRequestLocalization();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

/// <summary>Exposed so integration tests can use WebApplicationFactory&lt;Program&gt; later.</summary>
public partial class Program;
