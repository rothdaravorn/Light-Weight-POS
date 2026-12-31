using LightWeightPOS.Application.Checkout;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Application.Inventory;
using LightWeightPOS.Application.Settings;
using LightWeightPOS.Authorization;
using LightWeightPOS.Domain.Entities;
using LightWeightPOS.Domain.Enums;
using LightWeightPOS.Infrastructure.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StoreOptions = LightWeightPOS.Infrastructure.Options.StoreOptions;

namespace LightWeightPOS.Infrastructure.Data;

/// <summary>
/// Idempotent development seeding: roles and users from configuration (passwords via
/// user-secrets/environment), store settings, catalogue and optional sample sales history.
/// </summary>
public static class DbInitializer
{
    private const int SampleHistoryDays = 35;
    private const int SampleRandomSeed = 20261225;

    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");
        var options = provider.GetRequiredService<IOptions<SeedOptions>>().Value;

        if (!options.Enabled)
        {
            logger.LogInformation("Seeding is disabled (Seed:Enabled=false).");
            return;
        }

        var db = provider.GetRequiredService<ApplicationDbContext>();
        var roleManager = provider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var timeProvider = provider.GetRequiredService<TimeProvider>();
        var storeOptions = provider.GetRequiredService<IOptions<StoreOptions>>().Value;
        var now = timeProvider.GetUtcNow().UtcDateTime;

        await EnsureRolesAsync(roleManager, logger, cancellationToken);

        var users = new Dictionary<string, ApplicationUser>(StringComparer.Ordinal);
        users[Roles.Administrator] = await EnsureUserAsync(
            userManager, Roles.Administrator, options.AdminFullName, options.AdminEmail, options.AdminPassword, now, logger, cancellationToken);
        users[Roles.Manager] = await EnsureUserAsync(
            userManager, Roles.Manager, options.ManagerFullName, options.ManagerEmail, options.ManagerPassword, now, logger, cancellationToken);
        users[Roles.Cashier] = await EnsureUserAsync(
            userManager, Roles.Cashier, options.CashierFullName, options.CashierEmail, options.CashierPassword, now, logger, cancellationToken);

        var settings = await db.StoreSettings.FirstOrDefaultAsync(s => s.Id == StoreSettings.SingletonId, cancellationToken);
        if (settings is null)
        {
            settings = StoreSettingsDefaults.CreateDefault(now);
            db.StoreSettings.Add(settings);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Seeded default store settings.");
        }

        var mainBranch = await db.Branches.FirstOrDefaultAsync(b => b.Name == "Main Branch", cancellationToken);
        if (mainBranch is null)
        {
            mainBranch = new Branch
            {
                Name = "Main Branch",
                Description = "Head store",
                Address = settings.Address,
                IsActive = true,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            db.Branches.Add(mainBranch);
            logger.LogInformation("Seeded default main branch.");
        }

        if (!await db.Branches.AnyAsync(b => b.Name == "Tuol Kork Branch", cancellationToken))
        {
            db.Branches.Add(new Branch
            {
                Name = "Tuol Kork Branch",
                Description = "Neighborhood counter",
                Address = settings.Address,
                IsActive = true,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
            logger.LogInformation("Seeded sample Tuol Kork branch.");
        }

        await db.SaveChangesAsync(cancellationToken);

        var catalogSeeded = false;
        if (!await db.Products.AnyAsync(cancellationToken))
        {
            await SeedCatalogAndSalesAsync(db, settings, users, mainBranch.Id, users[Roles.Administrator].Id, options.IncludeSampleSales, now, storeOptions.TimeZoneId, logger, cancellationToken);
            catalogSeeded = true;
        }
        else
        {
            await SyncSeedCatalogueAsync(db, mainBranch.Id, users[Roles.Administrator].Id, now, logger, cancellationToken);
        }

        logger.LogInformation(
            "Seed complete. Catalogue newly seeded: {CatalogSeeded}; sample sales requested: {SampleSales}.",
            catalogSeeded,
            options.IncludeSampleSales);
    }

    private static async Task EnsureRolesAsync(RoleManager<IdentityRole> roleManager, ILogger logger, CancellationToken cancellationToken)
    {
        foreach (var role in Roles.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await roleManager.RoleExistsAsync(role))
            {
                continue;
            }

            var result = await roleManager.CreateAsync(new IdentityRole(role));
            EnsureSucceeded(result, $"Create role {role}");
            logger.LogInformation("Seeded role {Role}.", role);
        }
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string role,
        string fullName,
        string email,
        string password,
        DateTime nowUtc,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var cleanEmail = (email ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanEmail))
        {
            throw new InvalidOperationException($"Seed:{role}Email is not configured. Set it in appsettings.Development.json or environment variables.");
        }

        var existing = await userManager.FindByEmailAsync(cleanEmail);
        if (existing is not null)
        {
            return existing;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                $"Seed:{role}Password is not configured. Store it with user-secrets or environment variables before first run. " +
                $"Example: dotnet user-secrets set \"Seed:{role}Password\" \"<strong-password>\"");
        }

        var user = new ApplicationUser
        {
            UserName = cleanEmail,
            Email = cleanEmail,
            EmailConfirmed = true,
            FullName = string.IsNullOrWhiteSpace(fullName) ? role : fullName.Trim(),
            IsActive = true,
            CreatedAtUtc = nowUtc
        };

        var create = await userManager.CreateAsync(user, password);
        if (!create.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create seed user {cleanEmail}: {string.Join(" ", create.Errors.Select(e => e.Description))}");
        }

        var addRole = await userManager.AddToRoleAsync(user, role);
        EnsureSucceeded(addRole, $"Assign role {role} to {cleanEmail}");
        logger.LogInformation("Seeded user {Email} with role {Role}.", cleanEmail, role);
        return user;
    }

    private static async Task SeedCatalogAndSalesAsync(
        ApplicationDbContext db,
        StoreSettings settings,
        IReadOnlyDictionary<string, ApplicationUser> users,
        long branchId,
        string adminUserId,
        bool includeSampleSales,
        DateTime nowUtc,
        string timeZoneId,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var timeZone = TimeZoneHelper.Resolve(timeZoneId);
        var todayLocal = TimeZoneHelper.LocalToday(nowUtc, timeZone);
        var openingLocal = todayLocal.AddDays(-(SampleHistoryDays + 1));
        var openingUtc = TimeZoneHelper.ToUtc(openingLocal, timeZone);

        var categories = new Dictionary<string, Category>(StringComparer.OrdinalIgnoreCase);
        foreach (var seedCategory in SeedCategories)
        {
            var existing = await db.Categories.FirstOrDefaultAsync(c => c.Name == seedCategory, cancellationToken);
            if (existing is null)
            {
                existing = new Category { Name = seedCategory, IsActive = true, CreatedAtUtc = openingUtc };
                db.Categories.Add(existing);
            }

            categories[seedCategory] = existing;
        }

        // Build sample-sale drafts first so opening stock can cover historical sales while
        // still ending at the intended on-hand quantity for each product.
        var rng = new Random(SampleRandomSeed);
        var drafts = includeSampleSales
            ? BuildSampleSaleDrafts(rng, todayLocal, timeZone, settings.ReceiptPrefix)
            : [];
        var soldBySku = drafts.SelectMany(d => d.Items)
            .GroupBy(i => i.Product.Sku, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity), StringComparer.OrdinalIgnoreCase);

        var products = new Dictionary<string, Product>(StringComparer.OrdinalIgnoreCase);
        var openingAdjustments = new List<StockAdjustment>();

        foreach (var seed in SeedProducts)
        {
            var sold = soldBySku.GetValueOrDefault(seed.Sku, 0);
            var openingStock = seed.StockQuantity + sold;
            var product = new Product
            {
                Name = seed.Name,
                Sku = seed.Sku,
                Barcode = seed.Barcode,
                Category = categories[seed.CategoryName],
                UnitPrice = seed.UnitPrice,
                CostPrice = seed.CostPrice,
                IsTaxable = seed.IsTaxable,
                StockQuantity = openingStock,
                ReorderThreshold = seed.ReorderThreshold,
                ImagePath = SeedImagePath(seed.Sku),
                BranchId = branchId,
                IsActive = true,
                CreatedAtUtc = openingUtc
            };
            db.Products.Add(product);
            products[seed.Sku] = product;

            if (openingStock > 0)
            {
                openingAdjustments.Add(new StockAdjustment
                {
                    Product = product,
                    QuantityChange = openingStock,
                    StockBefore = 0,
                    StockAfter = openingStock,
                    Reason = InventoryReasons.OpeningStock,
                    Note = "Sample opening stock (development seed).",
                    AdjustedByUserId = adminUserId,
                    CreatedAtUtc = openingUtc
                });
            }
        }

        db.StockAdjustments.AddRange(openingAdjustments);

        var salesCreated = 0;
        var adjustmentsBeforeSales = 0;
        foreach (var draft in drafts.OrderBy(d => d.CreatedAtUtc).ThenBy(d => d.ReceiptNumber, StringComparer.Ordinal))
        {
            var cashier = users[draft.CashierRole];
            var inputs = draft.Items.Select(i => new PricingLineInput(
                products[i.Product.Sku].Id,
                i.Product.Name,
                i.Product.Sku,
                i.Product.IsTaxable,
                i.Product.UnitPrice,
                i.Quantity)).ToList();
            var pricing = PricingEngine.Calculate(inputs, draft.DiscountPercent, settings.TaxRatePercent);
            var exchangeRate = settings.ExchangeRateKhrPerUsd;
            var subtotalUsd = Money.ToUsd(pricing.SubtotalKhr, exchangeRate);
            var discountTotalUsd = Money.ToUsd(pricing.DiscountTotalKhr, exchangeRate);
            var taxTotalUsd = Money.ToUsd(pricing.TaxTotalKhr, exchangeRate);
            var totalUsd = Money.ToUsd(pricing.TotalKhr, exchangeRate);

            var sale = new Sale
            {
                ReceiptNumber = draft.ReceiptNumber,
                CheckoutToken = Guid.NewGuid(),
                CashierId = cashier.Id,
                BranchId = branchId,
                CreatedAtUtc = draft.CreatedAtUtc,
                Status = SaleStatus.Completed,
                SubtotalKhr = pricing.SubtotalKhr,
                SubtotalUsd = subtotalUsd,
                DiscountPercent = pricing.DiscountPercent,
                DiscountTotalKhr = pricing.DiscountTotalKhr,
                DiscountTotalUsd = discountTotalUsd,
                TaxRatePercent = pricing.TaxRatePercent,
                TaxTotalKhr = pricing.TaxTotalKhr,
                TaxTotalUsd = taxTotalUsd,
                TotalKhr = pricing.TotalKhr,
                TotalUsd = totalUsd,
                ExchangeRateKhrPerUsd = exchangeRate
            };

            for (var index = 0; index < draft.Items.Count; index++)
            {
                var item = draft.Items[index];
                var productEntity = products[item.Product.Sku];
                var pricedLine = pricing.Lines[index];
                sale.Items.Add(new SaleItem
                {
                    Product = productEntity,
                    ProductName = productEntity.Name,
                    Sku = productEntity.Sku,
                    Barcode = productEntity.Barcode,
                    Quantity = item.Quantity,
                    UnitPriceKhr = pricedLine.UnitPriceKhr,
                    LineTotalKhr = pricedLine.LineTotalKhr,
                    IsTaxable = productEntity.IsTaxable
                });
            }

            sale.Payment = BuildSeedPayment(draft, pricing.TotalKhr, totalUsd, exchangeRate, rng);
            db.Sales.Add(sale);

            foreach (var item in draft.Items)
            {
                var productEntity = products[item.Product.Sku];
                var before = productEntity.StockQuantity;
                var after = before - item.Quantity;
                if (after < 0)
                {
                    throw new InvalidOperationException($"Sample sale generation would make {productEntity.Sku} negative.");
                }

                productEntity.StockQuantity = after;
                productEntity.UpdatedAtUtc = draft.CreatedAtUtc;
                db.StockAdjustments.Add(new StockAdjustment
                {
                    Product = productEntity,
                    QuantityChange = -item.Quantity,
                    StockBefore = before,
                    StockAfter = after,
                    Reason = $"Sale {draft.ReceiptNumber}",
                    Note = "Sample sale movement (development seed).",
                    AdjustedByUserId = cashier.Id,
                    CreatedAtUtc = draft.CreatedAtUtc
                });
                adjustmentsBeforeSales++;
            }

            salesCreated++;
        }

        await db.SaveChangesAsync(cancellationToken);

        // Sanity check: seeded on-hand quantities should equal the intended catalogue values.
        foreach (var seed in SeedProducts)
        {
            var product = products[seed.Sku];
            if (product.StockQuantity != seed.StockQuantity)
            {
                throw new InvalidOperationException($"Seed stock mismatch for {seed.Sku}: expected {seed.StockQuantity}, got {product.StockQuantity}.");
            }
        }

        logger.LogInformation(
            "Seeded {Categories} categories, {Products} products, {Sales} sample sales and {Movements} stock movements.",
            SeedCategories.Length,
            SeedProducts.Length,
            salesCreated,
            openingAdjustments.Count + adjustmentsBeforeSales);
    }

    /// <summary>
    /// Keeps an already-seeded development catalogue in sync with seed metadata:
    /// fills missing product photos and adds products introduced in later seeds
    /// without touching custom edits, prices, stock or historical sales.
    /// </summary>
    private static async Task SyncSeedCatalogueAsync(
        ApplicationDbContext db,
        long branchId,
        string adminUserId,
        DateTime nowUtc,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var categories = new Dictionary<string, Category>(StringComparer.OrdinalIgnoreCase);
        foreach (var seedCategory in SeedCategories)
        {
            var existing = await db.Categories.FirstOrDefaultAsync(c => c.Name == seedCategory, cancellationToken);
            if (existing is null)
            {
                existing = new Category { Name = seedCategory, IsActive = true, CreatedAtUtc = nowUtc };
                db.Categories.Add(existing);
            }

            categories[seedCategory] = existing;
        }

        var addedProducts = 0;
        var photosUpdated = 0;
        foreach (var seed in SeedProducts)
        {
            var product = await db.Products.FirstOrDefaultAsync(p => p.Sku == seed.Sku, cancellationToken);
            if (product is null)
            {
                product = new Product
                {
                    Name = seed.Name,
                    Sku = seed.Sku,
                    Barcode = seed.Barcode,
                    Category = categories[seed.CategoryName],
                    UnitPrice = seed.UnitPrice,
                    CostPrice = seed.CostPrice,
                    IsTaxable = seed.IsTaxable,
                    StockQuantity = seed.StockQuantity,
                    ReorderThreshold = seed.ReorderThreshold,
                    ImagePath = SeedImagePath(seed.Sku),
                    BranchId = branchId,
                    IsActive = true,
                    CreatedAtUtc = nowUtc
                };
                db.Products.Add(product);
                addedProducts++;

                if (seed.StockQuantity > 0)
                {
                    db.StockAdjustments.Add(new StockAdjustment
                    {
                        Product = product,
                        QuantityChange = seed.StockQuantity,
                        StockBefore = 0,
                        StockAfter = seed.StockQuantity,
                        Reason = InventoryReasons.OpeningStock,
                        Note = "Seed catalogue sync (development seed).",
                        AdjustedByUserId = adminUserId,
                        CreatedAtUtc = nowUtc
                    });
                }
            }
            else if (string.IsNullOrWhiteSpace(product.ImagePath))
            {
                product.ImagePath = SeedImagePath(seed.Sku);
                product.UpdatedAtUtc = nowUtc;
                photosUpdated++;
            }
        }

        if (addedProducts > 0 || photosUpdated > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "Synced seed catalogue: {AddedProducts} new products and {PhotosUpdated} product photos.",
                addedProducts,
                photosUpdated);
        }
    }

    private static string SeedImagePath(string sku) => $"images/products/seed-{sku.ToLowerInvariant()}.png";

    private static Payment BuildSeedPayment(
        SampleSaleDraft draft,
        decimal totalKhr,
        decimal totalUsd,
        decimal exchangeRate,
        Random rng)
    {
        var payment = new Payment
        {
            Method = draft.Method,
            Status = PaymentStatus.Captured,
            Currency = draft.Currency,
            AmountKhr = totalKhr,
            AmountUsd = totalUsd,
            ExchangeRateKhrPerUsd = exchangeRate,
            PaidAtUtc = draft.CreatedAtUtc
        };

        switch (draft.Method)
        {
            case PaymentMethod.Cash when draft.Currency == CurrencyCode.Usd:
                payment.Provider = "cash";
                {
                    var roundedUp = Math.Ceiling(totalUsd);
                    var bill = Math.Ceiling(totalUsd / 5m) * 5m;
                    var tendered = rng.Next(0, 4) switch
                    {
                        0 => totalUsd,
                        1 => roundedUp,
                        2 => bill,
                        _ => Math.Ceiling(totalUsd / 10m) * 10m
                    };
                    tendered = Math.Max(tendered, totalUsd);
                    payment.AmountTendered = Money.RoundUsd(tendered);
                    payment.ChangeAmount = Money.RoundUsd(tendered - totalUsd);
                    payment.ChangeAmountUsd = payment.ChangeAmount;
                    payment.ChangeAmountKhr = Money.ToKhr(payment.ChangeAmount, exchangeRate);
                }

                break;

            case PaymentMethod.Cash when draft.Currency == CurrencyCode.Khr:
                payment.Provider = "cash";
                {
                    var step = rng.Next(0, 4) switch { 0 => 0m, 1 => 1000m, 2 => 5000m, _ => 10000m };
                    var tendered = step == 0m ? totalKhr : Math.Ceiling(totalKhr / step) * step;
                    tendered = Math.Max(tendered, totalKhr);
                    payment.AmountTendered = tendered;
                    payment.ChangeAmount = tendered - totalKhr;
                    payment.ChangeAmountKhr = payment.ChangeAmount;
                    payment.ChangeAmountUsd = Money.ToUsd(payment.ChangeAmount, exchangeRate);
                }

                break;

            case PaymentMethod.Khqr:
                payment.Provider = "KHQR dynamic (seed demo)";
                payment.Currency = draft.Currency;
                payment.AmountTendered = draft.Currency == CurrencyCode.Usd ? totalUsd : totalKhr;
                payment.ExternalReference = draft.ReceiptNumber;
                break;

            case PaymentMethod.Card:
                payment.Provider = "Standalone card terminal (manual entry)";
                payment.Currency = CurrencyCode.Usd;
                payment.AmountTendered = totalUsd;
                payment.ExternalReference = $"APR-{draft.CreatedAtUtc:yyMMdd}-{rng.Next(100000, 999999)}";
                break;
        }

        return payment;
    }

    private static List<SampleSaleDraft> BuildSampleSaleDrafts(
        Random rng,
        DateTime todayLocal,
        TimeZoneInfo timeZone,
        string receiptPrefix)
    {
        var prefix = StoreSettingsDefaults.NormalizePrefix(receiptPrefix);
        var drafts = new List<SampleSaleDraft>();
        var totalProducts = SeedProducts.Length;

        for (var daysAgo = SampleHistoryDays; daysAgo >= 1; daysAgo--)
        {
            var localDate = todayLocal.AddDays(-daysAgo);
            var isWeekend = localDate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var salesCount = rng.Next(4, 9) + (isWeekend ? 2 : 0);

            var minutes = Enumerable.Range(0, salesCount).Select(_ => rng.Next(0, 12 * 60)).OrderBy(m => m).ToList();
            for (var sequence = 0; sequence < salesCount; sequence++)
            {
                var receipt = $"{prefix}-{localDate:yyyyMMdd}-{sequence + 1:000000}";
                var createdAtUtc = TimeZoneHelper.ToUtc(localDate.AddHours(8).AddMinutes(minutes[sequence]), timeZone);
                var discount = rng.NextDouble() < 0.14 ? 5m : 0m;
                var cashierRole = discount > 0m || rng.NextDouble() < 0.18 ? Roles.Manager : Roles.Cashier;

                var methodRoll = rng.Next(0, 100);
                PaymentMethod method;
                CurrencyCode currency;
                if (methodRoll < 38)
                {
                    method = PaymentMethod.Cash;
                    currency = CurrencyCode.Khr;
                }
                else if (methodRoll < 50)
                {
                    method = PaymentMethod.Cash;
                    currency = CurrencyCode.Usd;
                }
                else if (methodRoll < 86)
                {
                    method = PaymentMethod.Khqr;
                    currency = rng.NextDouble() < 0.7 ? CurrencyCode.Khr : CurrencyCode.Usd;
                }
                else
                {
                    method = PaymentMethod.Card;
                    currency = CurrencyCode.Usd;
                }

                var lineCount = rng.Next(1, 5);
                var pickedIndexes = new HashSet<int>();
                while (pickedIndexes.Count < lineCount)
                {
                    pickedIndexes.Add(rng.Next(0, totalProducts));
                }

                var items = new List<SampleSaleLine>();
                foreach (var index in pickedIndexes.OrderBy(_ => rng.Next()))
                {
                    items.Add(new SampleSaleLine(SeedProducts[index], rng.Next(1, 4)));
                }

                drafts.Add(new SampleSaleDraft(receipt, createdAtUtc, cashierRole, method, currency, discount, items));
            }
        }

        return drafts;
    }

    private static void EnsureSucceeded(IdentityResult result, string action)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"{action} failed: {string.Join(" ", result.Errors.Select(e => e.Description))}");
        }
    }

    private static readonly string[] SeedCategories = ["Beverages", "Snacks", "Groceries", "Household", "Personal Care", "Fresh"];

    private static readonly SeedProduct[] SeedProducts =
    [
        new("Angkor Purified Water 1.5L", "BEV-WTR-15", "8850001000011", "Beverages", 3000m, 1800m, true, 48, 12),
        new("Koh Ker Coconut Water 1L", "BEV-COC-10", "8850001000028", "Beverages", 9000m, 6000m, true, 18, 6),
        new("Iced Lemon Tea 500ml", "BEV-ICE-50", "8850001000035", "Beverages", 3500m, 2200m, true, 36, 10),
        new("Khmer Black Coffee 250ml", "BEV-COF-25", "8850001000042", "Beverages", 4500m, 2800m, true, 24, 8),
        new("Khmer Iced Coffee 250ml", "BEV-COF-ICE", "8850001000271", "Beverages", 5000m, 3200m, true, 30, 10),
        new("Coconut Coffee 250ml", "BEV-COF-COC", "8850001000288", "Beverages", 5500m, 3500m, true, 24, 8),
        new("Condensed Milk Coffee 250ml", "BEV-COF-MLK", "8850001000295", "Beverages", 5000m, 3200m, true, 30, 10),
        new("Koh Ker Espresso Beans 250g", "BEV-COF-ESP", "8850001000301", "Beverages", 18500m, 13000m, true, 14, 5),
        new("Mondulkiri Robusta Ground Coffee 250g", "BEV-COF-ROB", "8850001000318", "Beverages", 15500m, 10500m, true, 16, 6),
        new("Ratanakiri Arabica Coffee Beans 250g", "BEV-COF-ARA", "8850001000325", "Beverages", 21500m, 15000m, true, 12, 5),
        new("Khmer 3-in-1 Coffee Mix 20g x 20", "BEV-COF-3IN", "8850001000332", "Beverages", 14500m, 9800m, true, 28, 8),
        new("Soy Milk 300ml", "BEV-SOY-30", "8850001000059", "Beverages", 3500m, 2000m, true, 30, 10),
        new("Sting Energy Drink 330ml", "BEV-ENE-33", "8850001000066", "Beverages", 3500m, 2100m, true, 7, 10),
        new("Banana Chips 100g", "SNK-BAN-100", "8850001000073", "Snacks", 5000m, 3000m, true, 22, 8),
        new("Rice Crackers 150g", "SNK-RIC-150", "8850001000080", "Snacks", 4500m, 2700m, true, 16, 6),
        new("Chocolate Wafer 90g", "SNK-WAF-090", "8850001000097", "Snacks", 4000m, 2400m, true, 28, 10),
        new("Roasted Cashews 160g", "SNK-CAS-160", "8850001000103", "Snacks", 15500m, 10500m, true, 5, 6),
        new("Instant Noodles 5-pack", "SNK-NDL-005", "8850001000110", "Snacks", 11000m, 7500m, true, 19, 8),
        new("Jasmine Rice 5kg", "GRO-RIC-005", "8850001000127", "Groceries", 26500m, 21000m, true, 14, 4),
        new("Fish Sauce 500ml", "GRO-FSH-500", "8850001000134", "Groceries", 5500m, 3600m, true, 20, 6),
        new("Palm Sugar 500g", "GRO-SUG-500", "8850001000141", "Groceries", 7500m, 4700m, true, 12, 5),
        new("Cooking Oil 1L", "GRO-OIL-001", "8850001000158", "Groceries", 9500m, 6500m, true, 17, 6),
        new("Sweet Chili Sauce 435ml", "GRO-CHL-435", "8850001000165", "Groceries", 8000m, 5000m, true, 11, 5),
        new("Canned Sardines 155g", "GRO-SAR-155", "8850001000172", "Groceries", 4000m, 2500m, true, 0, 8),
        new("Laundry Detergent 1kg", "HOU-LAU-001", "8850001000189", "Household", 13000m, 9000m, true, 15, 5),
        new("Dishwashing Liquid 500ml", "HOU-DSH-500", "8850001000196", "Household", 6500m, 4000m, true, 9, 6),
        new("Toilet Tissue 10 rolls", "HOU-TIS-010", "8850001000202", "Household", 14500m, 9500m, true, 8, 4),
        new("Garbage Bags 30 pcs", "HOU-GAR-030", "8850001000219", "Household", 8500m, 5000m, true, 13, 5),
        new("Herbal Toothpaste 140g", "PER-TOO-140", "8850001000226", "Personal Care", 7000m, 4200m, true, 21, 7),
        new("Bath Soap 100g", "PER-SOAP-100", "8850001000233", "Personal Care", 4000m, 2200m, true, 0, 8),
        new("Shampoo 320ml", "PER-SHA-320", "8850001000240", "Personal Care", 14500m, 9000m, true, 6, 6),
        new("Farm Eggs 10 pcs", "FRS-EGG-010", "8850001000257", "Fresh", 10000m, 7500m, false, 16, 6),
        new("Ripe Bananas 1kg", "FRS-BAN-001", "8850001000264", "Fresh", 5500m, 3500m, false, 10, 4)
    ];

    private sealed record SeedProduct(
        string Name,
        string Sku,
        string Barcode,
        string CategoryName,
        decimal UnitPrice,
        decimal CostPrice,
        bool IsTaxable,
        int StockQuantity,
        int ReorderThreshold);

    private sealed record SampleSaleDraft(
        string ReceiptNumber,
        DateTime CreatedAtUtc,
        string CashierRole,
        PaymentMethod Method,
        CurrencyCode Currency,
        decimal DiscountPercent,
        List<SampleSaleLine> Items);

    private sealed record SampleSaleLine(SeedProduct Product, int Quantity);
}
