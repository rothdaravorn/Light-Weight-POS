using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using LightWeightPOS.Application.Checkout;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Domain.Enums;
using LightWeightPOS.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LightWeightPOS.Tests;

/// <summary>
/// Boots the real ASP.NET Core pipeline (Program.cs) against an in-memory database, running the
/// real startup seeding path with the real services, Identity, antiforgery, security headers and Razor views.
/// Only the persistence provider, receipt sequence and SQL transaction wrapper are substituted.
/// </summary>
internal sealed class PosAppFactory : WebApplicationFactory<Program>
{
    public const string Password = "Smoke#Test2026!";
    public const string AdminEmail = "admin@smoke.local";
    public const string ManagerEmail = "manager@smoke.local";
    public const string CashierEmail = "cashier@smoke.local";

    private readonly string _databaseName = $"pos-smoke-{Guid.NewGuid():N}";
    private readonly InMemoryDatabaseRoot _root = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // The dummy SQL connection string only satisfies the startup guard; the DbContext is replaced below.
                ["ConnectionStrings:DefaultConnection"] = "Server=(smoke-test);Database=Unused;Trusted_Connection=True;TrustServerCertificate=True",
                ["Database:MigrateOnStartup"] = "false",
                ["Database:SeedOnStartup"] = "true",
                ["Store:TimeZoneId"] = "UTC",
                ["Seed:Enabled"] = "true",
                ["Seed:IncludeSampleSales"] = "true",
                ["Seed:AdminFullName"] = "Smoke Administrator",
                ["Seed:AdminEmail"] = AdminEmail,
                ["Seed:AdminPassword"] = Password,
                ["Seed:ManagerFullName"] = "Smoke Manager",
                ["Seed:ManagerEmail"] = ManagerEmail,
                ["Seed:ManagerPassword"] = Password,
                ["Seed:CashierFullName"] = "Smoke Cashier",
                ["Seed:CashierEmail"] = CashierEmail,
                ["Seed:CashierPassword"] = Password
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase(_databaseName, _root));

            // SQL Server-specific infrastructure replaced with deterministic test doubles.
            services.RemoveAll<ITransactionCoordinator>();
            services.AddScoped<ITransactionCoordinator, NoOpTransactionCoordinator>();
            services.RemoveAll<IReceiptNumberGenerator>();
            services.AddSingleton<IReceiptNumberGenerator, FixedReceiptNumberGenerator>();

            // CAPTCHA challenge storage is replaced with an always-valid test double so smoke
            // tests can exercise the rest of the sign-in pipeline without reading images.
            services.RemoveAll<LightWeightPOS.Application.Security.ICaptchaService>();
            services.AddSingleton<LightWeightPOS.Application.Security.ICaptchaService, AlwaysValidCaptchaService>();
        });
    }
}

public sealed class WebAppSmokeTests
{
    private static readonly Regex AntiforgeryInput = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static HttpClient CreateBrowser(PosAppFactory factory)
        => factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    private static async Task<string> GetAntiforgeryTokenAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        var html = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"GET {url} returned {(int)response.StatusCode}: {html[..Math.Min(html.Length, 1500)]}");
        var match = AntiforgeryInput.Match(html);
        Assert.True(match.Success, $"No antiforgery token found on {url}.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static async Task<string> SignInAsync(HttpClient client, string email, string password, string returnUrl)
    {
        var token = await GetAntiforgeryTokenAsync(client, "/Account/Login");

        var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["RememberMe"] = "false",
            ["ReturnUrl"] = returnUrl,
            ["__RequestVerificationToken"] = token
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(returnUrl, response.Headers.Location?.OriginalString);

        // Sign-in regenerates the antiforgery cookie, so API calls need a token from a page rendered
        // after authentication - exactly what the browser POS uses from the Checkout screen.
        return await GetAntiforgeryTokenAsync(client, "/Checkout");
    }

    private static async Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string url, string antiforgeryToken, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("RequestVerificationToken", antiforgeryToken);
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"Expected success but got {(int)response.StatusCode}: {json}");
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task Anonymous_IsChallengedForPagesAndApis_AndStartupSeedPopulatesRealisticData()
    {
        using var factory = new PosAppFactory();
        using var client = CreateBrowser(factory);

        // Pages redirect to the login screen; APIs answer with a problem+json 401 instead of HTML.
        var home = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, home.StatusCode);
        Assert.StartsWith("/Account/Login?returnUrl=", home.Headers.Location?.PathAndQuery, StringComparison.OrdinalIgnoreCase);

        var api = await client.GetAsync("/api/catalog");
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);
        Assert.Contains("application/problem+json", api.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("Smoke Administrator", await api.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // The login page renders inside the auth layout with its antiforgery token and security headers.
        var login = await client.GetAsync("/Account/Login");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal("nosniff", login.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", login.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("frame-ancestors 'none'", login.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Contains("Sign in to your counter", await login.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // A friendly status page is rendered for unknown browser URLs.
        var missing = await client.GetAsync("/this-page-does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var missingHtml = WebUtility.HtmlDecode(await missing.Content.ReadAsStringAsync());
        Assert.Contains("We couldn't find that page", missingHtml, StringComparison.Ordinal);
        Assert.Contains("404", missingHtml, StringComparison.Ordinal);

        // Startup seeding ran through the real DbInitializer against the in-memory store.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(6, await db.Categories.CountAsync());
        Assert.Equal(33, await db.Products.CountAsync());
        Assert.All(await db.Products.ToListAsync(), product => Assert.False(string.IsNullOrWhiteSpace(product.ImagePath)));
        Assert.Equal(3, await db.Users.CountAsync());
        Assert.Equal(1, await db.StoreSettings.CountAsync());
        Assert.True(await db.Products.CountAsync(p => p.StockQuantity == 0) >= 1);
        Assert.True(await db.Products.AnyAsync(p => p.StockQuantity > 0 && p.StockQuantity <= p.ReorderThreshold));

        var sales = await db.Sales.Include(s => s.Items).Include(s => s.Payment).ToListAsync();
        Assert.True(sales.Count > 100, $"Expected sample sales history, found {sales.Count}.");
        Assert.All(sales, sale =>
        {
            Assert.Equal(SaleStatus.Completed, sale.Status);
            Assert.Equal(sale.TotalKhr, sale.SubtotalKhr - sale.DiscountTotalKhr + sale.TaxTotalKhr);
            Assert.Equal(Money.ToUsd(sale.TotalKhr, sale.ExchangeRateKhrPerUsd), sale.TotalUsd);
            Assert.NotNull(sale.Payment);
            Assert.NotEmpty(sale.Items);
        });

        // Sample history never consumes today's receipt sequence or lands in the future.
        Assert.All(sales, sale => Assert.True(sale.CreatedAtUtc < DateTime.UtcNow.Date.AddDays(1)));
        Assert.True(sales.Any(s => s.DiscountPercent == 5m), "Expected some discounted sample sales.");
        Assert.True(sales.Select(s => s.Payment!.Method).Distinct().Count() == 3, "Expected cash, KHQR and card samples.");

        // The last sample sale movement chains into the final on-hand quantity.
        var water = await db.Products.SingleAsync(p => p.Sku == "BEV-WTR-15");
        Assert.Equal(48, water.StockQuantity);
        var adjustments = await db.StockAdjustments.Where(a => a.ProductId == water.Id).ToListAsync();
        Assert.Contains(adjustments, a => a.Reason == "Opening stock");
        Assert.Contains(adjustments, a => a.Reason.StartsWith("Sale ", StringComparison.Ordinal));
        Assert.Equal(48, adjustments.Sum(a => a.QuantityChange));
    }

    [Fact]
    public async Task Cashier_CanSignIn_Quote_CompleteIdempotentCashSale_AndIsBlockedFromManagementPages()
    {
        using var factory = new PosAppFactory();
        using var client = CreateBrowser(factory);
        var token = await SignInAsync(client, PosAppFactory.CashierEmail, PosAppFactory.Password, "/Checkout");

        // The POS terminal page renders with its configuration data attributes and no-store caching.
        var checkoutPage = await client.GetAsync("/Checkout");
        Assert.Equal(HttpStatusCode.OK, checkoutPage.StatusCode);
        var html = await checkoutPage.Content.ReadAsStringAsync();
        Assert.Contains("id=\"pos-app\"", html, StringComparison.Ordinal);
        Assert.Contains("data-can-discount=\"false\"", html, StringComparison.Ordinal);
        Assert.Contains("data-khqr-enabled=\"true\"", html, StringComparison.Ordinal);
        Assert.Contains("data-cash-currency=\"Khr\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"summary-total-khr\"", html, StringComparison.Ordinal);
        Assert.Contains("/js/checkout.js", html, StringComparison.Ordinal);

        // Cashier can read the catalog; the fresh water product is taxable at 3,000 KHR.
        var catalog = await ReadJsonAsync(await client.GetAsync("/api/catalog"));
        var water = catalog.GetProperty("products").EnumerateArray()
            .Single(p => p.GetProperty("sku").GetString() == "BEV-WTR-15");
        var waterId = water.GetProperty("id").GetInt32();
        Assert.Equal(3000m, water.GetProperty("unitPriceKhr").GetDecimal());
        Assert.Equal(0.73m, water.GetProperty("unitPriceUsd").GetDecimal());
        Assert.True(water.GetProperty("isTaxable").GetBoolean());
        Assert.Equal(48, water.GetProperty("stockQuantity").GetInt32());

        // The POS script must call the real catalog route (with optional search/category query params).
        var posScript = await client.GetStringAsync("/js/checkout.js");
        Assert.Contains("return \"/api/catalog\" +", posScript, StringComparison.Ordinal);
        Assert.DoesNotContain("/api/catalog/products", posScript, StringComparison.Ordinal);
        var filtered = await ReadJsonAsync(await client.GetAsync("/api/catalog?search=Angkor"));
        Assert.Single(filtered.GetProperty("products").EnumerateArray());

        // Changing the cart on the client cannot influence pricing: the server recomputes the quote.
        var quote = await ReadJsonAsync(await PostJsonAsync(client, "/api/checkout/quote", token, new
        {
            items = new[] { new { productId = waterId, quantity = 2 } },
            discountPercent = 0
        }));
        Assert.Equal(6000m, quote.GetProperty("subtotalKhr").GetDecimal());
        Assert.Equal(600m, quote.GetProperty("taxTotalKhr").GetDecimal());
        Assert.Equal(6600m, quote.GetProperty("totalKhr").GetDecimal());
        Assert.Equal(1.46m, quote.GetProperty("subtotalUsd").GetDecimal());
        Assert.Equal(0.15m, quote.GetProperty("taxTotalUsd").GetDecimal());
        Assert.Equal(1.61m, quote.GetProperty("totalUsd").GetDecimal());
        Assert.Equal(4100m, quote.GetProperty("exchangeRateKhrPerUsd").GetDecimal());

        // Cashiers may not apply a manual discount, not even through a direct API call.
        var forbiddenDiscount = await PostJsonAsync(client, "/api/checkout/quote", token, new
        {
            items = new[] { new { productId = waterId, quantity = 2 } },
            discountPercent = 5
        });
        Assert.Equal((HttpStatusCode)422, forbiddenDiscount.StatusCode);
        Assert.Contains("discountPercent", await forbiddenDiscount.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Completing the sale with KHR cash tenders 10,000 riel against 6,600 due and returns 3,400 change.
        var checkoutToken = Guid.NewGuid();
        var completeBody = new
        {
            checkoutToken,
            items = new[] { new { productId = waterId, quantity = 2 } },
            discountPercent = 0,
            payment = new { method = "Cash", currency = "Khr", tenderedAmount = 10000m }
        };

        var completed = await ReadJsonAsync(await PostJsonAsync(client, "/api/checkout/complete", token, completeBody));
        var saleId = completed.GetProperty("saleId").GetInt64();
        var receiptNumber = completed.GetProperty("receiptNumber").GetString();
        Assert.Matches(@"^BM-\d{8}-\d{6}$", receiptNumber);
        Assert.Equal(6600m, completed.GetProperty("totalKhr").GetDecimal());
        Assert.Equal(1.61m, completed.GetProperty("totalUsd").GetDecimal());
        Assert.Equal(600m, completed.GetProperty("taxTotalKhr").GetDecimal());
        Assert.Equal(0.15m, completed.GetProperty("taxTotalUsd").GetDecimal());
        var payment = completed.GetProperty("payment");
        Assert.Equal("Cash", payment.GetProperty("method").GetString());
        Assert.Equal("Khr", payment.GetProperty("currency").GetString());
        Assert.Equal(6600m, payment.GetProperty("amountKhr").GetDecimal());
        Assert.Equal(10000m, payment.GetProperty("amountTendered").GetDecimal());
        Assert.Equal(3400m, payment.GetProperty("changeAmount").GetDecimal());
        Assert.Equal(3400m, payment.GetProperty("changeAmountKhr").GetDecimal());
        Assert.Equal(0.83m, payment.GetProperty("changeAmountUsd").GetDecimal());

        // A browser retry with the same checkout token is idempotent: same receipt, stock deducted once.
        var retried = await ReadJsonAsync(await PostJsonAsync(client, "/api/checkout/complete", token, completeBody));
        Assert.Equal(saleId, retried.GetProperty("saleId").GetInt64());
        Assert.Equal(receiptNumber, retried.GetProperty("receiptNumber").GetString());

        var afterSale = await ReadJsonAsync(await client.GetAsync("/api/catalog"));
        var waterAfter = afterSale.GetProperty("products").EnumerateArray()
            .Single(p => p.GetProperty("id").GetInt32() == waterId);
        Assert.Equal(46, waterAfter.GetProperty("stockQuantity").GetInt32());

        // The sale is searchable in the cashier's own sales history and opens its receipt view.
        var salesPage = await client.GetAsync($"/Sales?search={Uri.EscapeDataString(receiptNumber!)}");
        Assert.Equal(HttpStatusCode.OK, salesPage.StatusCode);
        var salesHtml = await salesPage.Content.ReadAsStringAsync();
        Assert.Contains(receiptNumber!, salesHtml, StringComparison.Ordinal);

        var saleDetails = await client.GetAsync($"/Sales/Details/{saleId}");
        Assert.Equal(HttpStatusCode.OK, saleDetails.StatusCode);
        Assert.Contains("Angkor Purified Water 1.5L", await saleDetails.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Cashiers cannot reach management pages or mutation endpoints.
        var reports = await client.GetAsync("/Reports");
        Assert.Equal(HttpStatusCode.Redirect, reports.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", reports.Headers.Location?.PathAndQuery, StringComparison.Ordinal);

        var settings = await client.GetAsync("/Settings");
        Assert.Equal(HttpStatusCode.Redirect, settings.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", settings.Headers.Location?.PathAndQuery, StringComparison.Ordinal);

        var adjustStock = await client.GetAsync($"/Inventory/Adjust/{waterId}");
        Assert.Equal(HttpStatusCode.Redirect, adjustStock.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", adjustStock.Headers.Location?.PathAndQuery, StringComparison.Ordinal);

        // Signing out clears the session; the API rejects the next call with 401.
        var logout = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Equal("/Account/Login", logout.Headers.Location?.ToString());

        var afterLogout = await client.GetAsync("/api/catalog");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task ApiPosts_RequireAntiforgeryToken_AndApiErrorsUseProblemJson()
    {
        using var factory = new PosAppFactory();
        using var client = CreateBrowser(factory);
        var token = await SignInAsync(client, PosAppFactory.ManagerEmail, PosAppFactory.Password, "/Reports");

        // Without the antiforgery header the JSON POST is rejected before reaching the action.
        using var noToken = new HttpRequestMessage(HttpMethod.Post, "/api/checkout/quote")
        {
            Content = JsonContent.Create(new { items = new[] { new { productId = 1, quantity = 1 } }, discountPercent = 0 })
        };
        var rejected = await client.SendAsync(noToken);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        // With the header, business validation errors are returned as 422 problem details with field keys.
        var invalid = await PostJsonAsync(client, "/api/checkout/complete", token, new
        {
            checkoutToken = Guid.NewGuid(),
            items = new[] { new { productId = 1, quantity = 1 } },
            discountPercent = 0,
            payment = new { method = "Card", currency = "Usd", cardReference = "X" }
        });
        Assert.Equal((HttpStatusCode)422, invalid.StatusCode);
        Assert.Contains("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);
        var problem = JsonDocument.Parse(await invalid.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(422, problem.GetProperty("status").GetInt32());
        Assert.True(problem.GetProperty("errors").TryGetProperty("payment.cardReference", out _));

        // Managers can open reports and inventory, but administrator-only areas stay closed.
        var reportsPage = await client.GetAsync("/Reports");
        Assert.Equal(HttpStatusCode.OK, reportsPage.StatusCode);
        Assert.Contains("Dashboard", await reportsPage.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var rangePage = await client.GetAsync("/Reports/Range?from=2026-12-01&to=2026-12-25");
        Assert.Equal(HttpStatusCode.OK, rangePage.StatusCode);

        var inventoryPage = await client.GetAsync("/Inventory");
        Assert.Equal(HttpStatusCode.OK, inventoryPage.StatusCode);

        var usersPage = await client.GetAsync("/Users");
        Assert.Equal(HttpStatusCode.Redirect, usersPage.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", usersPage.Headers.Location?.PathAndQuery, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Administrator_CanOpenSettingsAndUsers_AndPasswordPolicyLocksOutAfterFiveFailures()
    {
        using var factory = new PosAppFactory();
        using var client = CreateBrowser(factory);
        await SignInAsync(client, PosAppFactory.AdminEmail, PosAppFactory.Password, "/");

        var settingsPage = await client.GetAsync("/Settings");
        Assert.Equal(HttpStatusCode.OK, settingsPage.StatusCode);
        Assert.Contains("Borey Mart", await settingsPage.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var usersPage = await client.GetAsync("/Users");
        Assert.Equal(HttpStatusCode.OK, usersPage.StatusCode);
        Assert.Contains(PosAppFactory.CashierEmail, await usersPage.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Five wrong passwords lock the account; even the correct password is refused during lockout.
        using var attacker = CreateBrowser(factory);
        var loginToken = await GetAntiforgeryTokenAsync(attacker, "/Account/Login");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var failed = await attacker.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = PosAppFactory.CashierEmail,
                ["Password"] = "Wrong#Password1!",
                ["RememberMe"] = "false",
                ["ReturnUrl"] = "",
                ["__RequestVerificationToken"] = loginToken
            }));
            Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
        }

        var locked = await attacker.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = PosAppFactory.CashierEmail,
            ["Password"] = PosAppFactory.Password,
            ["RememberMe"] = "false",
            ["ReturnUrl"] = "",
            ["__RequestVerificationToken"] = loginToken
        }));
        Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
        Assert.Contains("temporarily locked", await locked.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Only the failed attempts count toward lockout; the correct password above did not reset it.
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
        var cashier = await userManager.FindByEmailAsync(PosAppFactory.CashierEmail);
        Assert.NotNull(cashier);
        Assert.True(await userManager.IsLockedOutAsync(cashier!));
    }
}
