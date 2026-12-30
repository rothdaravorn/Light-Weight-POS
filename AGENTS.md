# AGENTS.md

Operational guide for AI coding agents in this repository. `README.md` is the user-facing source of truth for setup, business rules and the manual verification checklist; this file is the short contract for making changes safely.

## Repository at a glance

- **Product:** "Borey Mart" lightweight POS for a neighborhood mart — checkout with dual KHR/USD, KHQR, inventory, products, sales history, reports, settings, users.
- **Stack:** ASP.NET Core MVC on `net11.0`, EF Core 11 + SQL Server, ASP.NET Core Identity, custom Razor views + plain CSS/vanilla JS, `QRCoder` for local QR PNGs. No npm, CDN, web fonts or other external runtime dependencies.
- **Projects:** `src/LightWeightPOS.Web` (app) and `tests/LightWeightPOS.Tests` (xUnit); both in `LightWeightPOS.sln`.
- **Git:** `main` tracks `origin` (`https://github.com/rothdaravorn/Light-Weight-POS.git`). Only commit or push when the user asks.

## Environment notes (this Windows machine)

- The .NET 11 SDK is user-local. Start every shell with `$env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"`; the system `dotnet` is runtime-only.
- `dotnet-ef` 11.0.1 is a local tool from root `dotnet-tools.json` (not `.config/dotnet-tools.json`). Run `dotnet tool restore` if it is missing.
- PowerShell 5.1: no `&&`/`Join-String`, and the execution policy blocks `npm.ps1`/`npx.ps1`. Call Node tools as `cmd /c npx ...` or `node ...`.
- **SQL Server Express is available locally** as service `MSSQL$SQLEXPRESS` on `localhost\SQLEXPRESS` (Windows authentication). LocalDB is **not** installed: never use `(localdb)\...` in connection strings (`(localdb)\SQLEXPRESS` is not a valid instance name — when the connection string is wrong the app still starts but database-backed APIs fail and the POS shows "Couldn't load products"). Development config targets `Database=BoreyMartPos` on `localhost\SQLEXPRESS`; a legacy `LightWeightPOS` database from earlier local runs also exists on the instance. Inspect with `sqlcmd -S "localhost\SQLEXPRESS" -E -C -d BoreyMartPos -Q "..."`. No Docker in this environment. Do not claim UI flows were verified unless they actually were.
- Temp scripts go under `%TEMP%\opencode`.

## Commands

```powershell
$env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"

dotnet tool restore                                   # local dotnet-ef
dotnet build LightWeightPOS.sln -v minimal            # expect 0 warnings, 0 errors
dotnet test LightWeightPOS.sln --no-build -v minimal  # expect 103 passed, 0 failed
node --check src\LightWeightPOS.Web\wwwroot\js\app.js
node --check src\LightWeightPOS.Web\wwwroot\js\checkout.js

# Run (Development defaults: SQL Server Express localhost\SQLEXPRESS, DB BoreyMartPos; migrate + seed on startup; seed passwords required via user-secrets)
dotnet run --project src\LightWeightPOS.Web --launch-profile https

# Migration (design-time host only; keep startup migrate/seed disabled for the command)
$env:ASPNETCORE_ENVIRONMENT = "Development"; $env:Database__MigrateOnStartup = "false"; $env:Database__SeedOnStartup = "false"
dotnet ef migrations add <Name> --project src\LightWeightPOS.Web --startup-project src\LightWeightPOS.Web --output-dir Infrastructure\Data\Migrations
dotnet ef database update --project src\LightWeightPOS.Web --startup-project src\LightWeightPOS.Web
```

## Where things live

| Area | Location |
|---|---|
| Entities, enums, role constants | `src/LightWeightPOS.Web/Domain`, `Authorization/Roles.cs` |
| Business logic / DTOs | `src/LightWeightPOS.Web/Application/<Area>` (Catalog, Categories, Checkout, Common, Inventory, Payments, Products, Reports, Sales, Settings) |
| EF context, configs, migrations, seed | `src/LightWeightPOS.Web/Infrastructure/Data` |
| Identity details, options | `Infrastructure/Identity`, `Infrastructure/Options` (`StoreOptions`, `SeedOptions`) |
| MVC controllers | `src/LightWeightPOS.Web/Web/Controllers` (JSON: `Api/CatalogApiController`, `Api/CheckoutApiController`) |
| API error filter, MVC helpers | `Web/Filters/ApiExceptionFilterAttribute.cs`, `Web/Helpers` |
| View models | `src/LightWeightPOS.Web/ViewModels` |
| Razor views | `src/LightWeightPOS.Web/Views` — **project root, not `Web/Views`** |
| CSS / JS / favicon | `src/LightWeightPOS.Web/wwwroot` (`css/site.css`, `css/checkout.css`, `js/app.js`, `js/checkout.js`, `favicon.svg`) |
| Tests | `tests/LightWeightPOS.Tests` |

## Invariants — do not break

### Checkout and money

- The browser sends **only** product IDs, quantities, discount percent, payment details and `checkoutToken`. Every price, discount, tax, total, exchange conversion, stock check and permission check is recomputed on the server by the shared `PricingEngine`. Never accept totals or unit prices from the client, and keep `quote`, `complete` and seed sales using the same engine.
- **KHR is the base currency**: product `UnitPrice`/`CostPrice` are whole riel (`decimal(18,0)`), and KHR amounts are authoritative on quotes, sales, sale items, payments and reports. USD fields are derived equivalents via `Money.ToUsd(khr, rate)` and must never drive pricing. Rounding is `MidpointRounding.AwayFromZero`: KHR whole riel (unit price rounded before extending a line), USD 2 decimals; rules live in `Application/Common/Money.cs` and `PricingEngine`.
- Prices are tax-exclusive; the global tax rate applies only to `IsTaxable` lines. Order: subtotal → discount percent of subtotal → tax on the discounted taxable base → total = subtotal − discount + tax, all in KHR; totalUsd = round(totalKhr / `ExchangeRateKhrPerUsd`, 2). Cash and KHQR accept KHR (default) or USD; card stays USD-only through `ICardPaymentGateway`.
- Discounts are order-level percent. Cashiers get a server-side rejection for any non-zero discount; Manager/Administrator are capped by `MaxManualDiscountPercent`.
- `POST /api/checkout/complete` must stay inside the serializable transaction (`ITransactionCoordinator` → `SqlServerTransactionCoordinator`). Idempotency: same `CheckoutToken` + same cashier returns the original sale with no second stock deduction or receipt number; another cashier reusing the token gets `409`. `Product.RowVersion` guards concurrent stock updates. Stock must never go negative.
- Receipt numbers come only from `IReceiptNumberGenerator` → SQL sequence `dbo.ReceiptNumberSequence`, formatted `{PREFIX}-{local yyyyMMdd}-{seq:000000}` in the store time zone. Seed sales use their own historical numbers and must not consume the sequence for today.
- KHQR is local only: `KhqrPayloadBuilder` builds the EMVCo-style TLV payload (CRC-16/CCITT-FALSE, poly `0x1021`, init `0xFFFF`) and `QRCoderRenderer` returns a PNG data URL. Preview is valid for 5 minutes. Payment confirmation is manual by the cashier — there is no Bakong API call or webhook. Keep ASCII sanitisation and field length limits.
- Card payments are USD-only through `ICardPaymentGateway`. The default `ManualCardTerminalGateway` is unconfigured and requires a 2–64 character terminal reference entered by the cashier. When a configured gateway is registered, `AuthorizeAsync` must be called and its provider/reference stored; declines reject the sale with nothing persisted.

### Roles and access

- `Administrator`: everything, including Settings and Users. `Manager`: checkout, product/category management, inventory, all sales, reports, discounts up to the configured cap — but not Settings or Users. `Cashier`: checkout, read-only Products, own Sales only, no discounts, no Inventory adjustments, no Reports/Settings/Users. There is no public sign-up.
- Enforce permissions server-side on every controller/action (`[Authorize(Roles = ...)]`, `Roles.Management`), not only by hiding navigation. Cashier sales queries must filter by `CashierId` in the service/query layer.
- `AccountController` must not have a class-level `[AllowAnonymous]`: only Login GET/POST and AccessDenied are anonymous; Logout requires authentication. Role changes and deactivation must refresh the security stamp so sessions drop within the 2-minute validation interval.

### Reports and seeding

- Reports exclude `Voided` sales, group days/months in the store time zone (`Store:TimeZoneId`, default `Asia/Phnom_Penh`), convert local dates to half-open UTC bounds, and validate the range. Totals are computed in `ReportService` and covered by tests; keep dashboard, range report and view models consistent.
- `DbInitializer` is idempotent, deterministic (fixed `Random` seed) and opt-in via `Database:SeedOnStartup=true` + `Seed:Enabled=true`. Seed passwords come only from `Seed:AdminPassword` / `Seed:ManagerPassword` / `Seed:CashierPassword` (user-secrets or environment). Seed data: 6 categories, 26 products with whole-riel KHR prices/costs, 3 low-stock + 2 out-of-stock, 35 days of KHR-primary sample sales ending yesterday (never today; ~38% cash KHR, 12% cash USD, 36% KHQR, 14% card USD), opening stock + chained `StockAdjustment` rows that reconcile to the final catalogue stock. Update the integration test expectations if seed data intentionally changes.

## Security rules

- No credentials, real passwords or secret connection strings in `appsettings*.json` or any committed file. Use `dotnet user-secrets --project src\LightWeightPOS.Web set "..."` or environment variables (`Section__Key`).
- Keep global `AutoValidateAntiforgeryToken`. Any JS `POST` to an API must send the hidden form token as the `RequestVerificationToken` header; HTML forms rely on the tag helper.
- API auth responses must stay `401`/`403` with content type `application/problem+json` (the cookie events in `Program.cs` pass `contentType` explicitly). Business-rule failures go through `CheckoutValidationException` → `422` `ValidationProblemDetails` with field keys; unexpected API errors via `ApiExceptionFilter` → problem details without stack traces.
- Keep the security headers/CSP in `Program.cs`: no inline `<script>`, no `eval`, no external hosts, styles self-hosted. Dynamic inline `style` attributes are the only allowed inline style usage. Add new scripts as files under `wwwroot/js` and reference them with `<script src>`.
- Build DOM in JS with `createElement`/`textContent` and `dataset` (see `checkout.js`), not `innerHTML` with server/user strings. Do not use `Html.Raw` on user-controlled data in views.
- Keep model validation and service-side validation in sync: client checks are UX only; the service/controller must reject invalid input.
- Status pages are re-executed to `/Home/StatusCode/{0}`; the action parameter is bound from the route value (`id`). `UseHsts`, HTTPS redirection and the generic error page apply outside Development — do not weaken them.

## Razor and frontend conventions

- Views live in `src/LightWeightPOS.Web/Views`; Razor view lookup breaks if they are moved under `Web/Views` (an earlier bug caught by smoke tests).
- `wwwroot/js/checkout.js` reads the IDs/data attributes rendered in `Views/Checkout/Index.cshtml`; keep both in sync.
- Preserve POS JS behaviours: regenerate/retain `checkoutToken` only per the idempotency rules; regenerate or invalidate the quote after any cart/discount/payment-method/currency change; clear and ignore stale in-flight KHQR previews (`qrSeq`/`requestKey` guards); block Complete until the fresh quote matches the cart ("Waiting for the cart total"); reset state after a completed sale.
- Styling is custom CSS with the existing palette (warm paper, forest green, papaya accent), inline SVG sprite icons in `Views/Shared/_SvgSprite.cshtml`/`_Icon.cshtml`, system font stack, responsive desktop/tablet/mobile layouts and accessible labels/focus handling. No frameworks, no remote fonts/icons/CDNs.
- There is no JS build step; run `node --check` after editing JS.

## EF Core and migrations

- Change entities/configurations first, then generate a migration with the `dotnet ef migrations add` command above. Do not hand-edit generated migrations unless reviewing a concrete defect, and never delete or rename the model snapshot. Review generated migrations for the receipt sequence, `rowversion`, unique indexes (`Sales.CheckoutToken`, `Sales.ReceiptNumber`, `Payments.SaleId`, `Products.Sku`, `Products.Barcode`, `Categories.Name`), decimal precisions and delete behaviours.
- Keep money as `decimal`; do not switch to `double`/`float`.
- Migrations can be applied here against SQL Server Express with the `dotnet ef database update` command above (Development config, database `BoreyMartPos`). The dev database was created and seeded this way; re-create/re-seed it after schema or seed changes by dropping `BoreyMartPos` (via `dotnet ef database drop --force`) and running the app or `database update` + Development startup again. `KhrBaseCurrency` renames/interprets legacy USD columns as KHR rather than converting historical rows, so always drop/re-seed an existing pre-KHR dev database.

## Tests

- `tests/LightWeightPOS.Tests` — 103 tests, all passing; zero build warnings is the baseline.
  - `PricingEngineTests.cs`, `KhqrPayloadBuilderTests.cs`, `TimeZoneHelperTests.cs`, `StoreSettingsServiceTests.cs`, `ReportServiceTests.cs`: unit rules.
  - `CheckoutServiceTests.cs`: quoting, permissions, idempotency, stock failures, cash/KHQR/card, gateway behavior.
  - `WebAppSmokeTests.cs`: boots the real `Program` pipeline via `PosAppFactory` (InMemory provider, no-op transaction coordinator, fake receipt generator/QR/card, real startup seeding, smoke seed users/password) and exercises login/logout, lockout, antiforgery, role redirects, API problem+json, quote/complete/retry, stock deduction, sales views, reports, settings/users denial.
  - `TestFakes.cs`: `FixedTimeProvider`, `FixedReceiptNumberGenerator`, `NoOpTransactionCoordinator`, `FakeQrCodeRenderer`, `FakeCardPaymentGateway`, `TestOptions.Store("UTC")`.
- Run the full suite before handing work back. Add unit tests next to the area you change; change `TestFakes` only when a new dependency needs a test double. Tests must not need a real database or network. Use `Assert` from xUnit and keep time deterministic via `FixedTimeProvider`/UTC store option.

## Generated files and workspace hygiene

- `opencode.json` configures the local MCP server `document-generator` (`cmd /c npx --yes document-generator-mcp@1.0.9`); `generated_documents/` is its ignored output. Earlier generated README documents are local-only — do not commit them.
- `bin/`, `obj/`, `TestResults/`, logs, certificates, `.env` and `appsettings.Local.json` stay ignored.
- Update `README.md` whenever setup, business rules, seed data, permissions or verification steps change, and keep `AGENTS.md` consistent with it. Do not duplicate the full README here.
- Be explicit about what was verified in this environment versus what still needs a live browser run.
