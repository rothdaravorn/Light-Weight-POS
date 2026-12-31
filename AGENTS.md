# AGENTS.md

Operational guide for AI coding agents in this repository. `README.md` is the user-facing source of truth for setup, business rules and the manual verification checklist; it is kept broadly in sync but trust the code/config when they disagree and update README as you go.

## Repository at a glance

- **Product:** "Borey Mart" / "Light Weight POS" lightweight POS for a neighborhood mart — checkout with dual KHR/USD, KHQR, multiple open carts, inventory, products (with photos), sales history, reports, settings/security policy, users (email or phone sign-in), branches, audit trail. Auth is branded "Light Weight POS" (brand-text still "Borey Mart").
- **Stack:** ASP.NET Core MVC on `net11.0`, EF Core 11 + SQL Server (optional EF InMemory dev provider), ASP.NET Core Identity, custom Razor views + plain CSS/vanilla JS, `QRCoder` for local QR PNGs, local server-rendered SVG CAPTCHA. No npm, CDN, web fonts or other external runtime dependencies.
- **Projects:** `src/LightWeightPOS.Web` (app) and `tests/LightWeightPOS.Tests` (xUnit); both in `LightWeightPOS.sln`.
- **Design:** `DESIGN.md` documents the visual system (colors, spacing, a11y/touch rules, anti-patterns); CSS tokens live in `wwwroot/css/site.css` (`:root`). No frameworks/raw hex in views.
- **Git:** `main` tracks `origin` (`https://github.com/rothdaravorn/Light-Weight-POS.git`). Only commit or push when the user asks.
- **No CI / pre-commit / `.editorconfig`** in-repo. Trust the commands below and the existing tests; don't look for missing workflow files.

## Environment notes (this Windows machine)

- The .NET 11 SDK is user-local. Start every shell with `$env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"`; the system `dotnet` is runtime-only.
- `dotnet-ef` 11.0.1 is a local tool from root `dotnet-tools.json` (not `.config/dotnet-tools.json`). Run `dotnet tool restore` if it is missing.
- PowerShell 5.1: no `&&`/`Join-String`, and the execution policy blocks `npm.ps1`/`npx.ps1`. Call Node tools as `cmd /c npx ...` or `node ...`.
- **SQL Server Express is available locally** as service `MSSQL$SQLEXPRESS` on `localhost\SQLEXPRESS` (Windows authentication). LocalDB is **not** installed: never use `(localdb)\...` in connection strings (`(localdb)\SQLEXPRESS` is not a valid instance name — when the connection string is wrong the app still starts but database-backed APIs fail and the POS shows "Couldn't load products"). Development config targets `Database=BoreyMartPos` on `localhost\SQLEXPRESS`; a legacy `LightWeightPOS` database from earlier local runs also exists on the instance. Inspect with `sqlcmd -S "localhost\SQLEXPRESS" -E -C -d BoreyMartPos -Q "..."`. No Docker in this environment. Do not claim UI flows were verified unless they actually were.
- Temp scripts go under `%TEMP%\opencode`.

## Commands (run from repo root)

```powershell
$env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"   # required in every new shell on this machine

dotnet tool restore                                   # local dotnet-ef (root dotnet-tools.json)
dotnet build LightWeightPOS.sln -v minimal            # baseline: 0 warnings, 0 errors
dotnet test LightWeightPOS.sln -v minimal             # baseline: 119 passed, 0 failed
dotnet test tests\LightWeightPOS.Tests --filter "FullyQualifiedName~CheckoutServiceTests"  # single test/class
node --check src\LightWeightPOS.Web\wwwroot\js\app.js
node --check src\LightWeightPOS.Web\wwwroot\js\checkout.js
node --check src\LightWeightPOS.Web\wwwroot\js\login.js

# Run (Dev: SQL Server Express localhost\SQLEXPRESS, DB BoreyMartPos; migrate+seed on startup; seed passwords required via user-secrets)
dotnet run --project src\LightWeightPOS.Web --launch-profile https
# Dev without SQL (uses EF InMemory; still needs a non-empty ConnectionStrings:DefaultConnection, so run with Dev profile).
# Clear $env:Database__Provider before running dotnet ef commands, or the design-time host uses InMemory too.
$env:Database__Provider = "InMemory"; dotnet run --project src\LightWeightPOS.Web --launch-profile https

# Migration (design-time host only; keep startup migrate/seed disabled for the command)
$env:ASPNETCORE_ENVIRONMENT = "Development"; $env:Database__MigrateOnStartup = "false"; $env:Database__SeedOnStartup = "false"
dotnet ef migrations add <Name> --project src\LightWeightPOS.Web --startup-project src\LightWeightPOS.Web --output-dir Infrastructure\Data\Migrations
dotnet ef database update --project src\LightWeightPOS.Web --startup-project src\LightWeightPOS.Web
```

## Where things live

| Area | Location |
|---|---|
| Entities, enums, role constants | `src/LightWeightPOS.Web/Domain`, `Authorization/Roles.cs` (`Branch`, `AuditLog`; `Product.ImagePath`, extra `StoreSettings` fields) |
| Business logic / DTOs | `src/LightWeightPOS.Web/Application/<Area>` (Audit, Branches, Catalog, Categories, Checkout, Common, Inventory, Payments, Products, Reports, Sales, Security, Settings) |
| Feature services | `Application/Security/{SecurityPolicy,CaptchaService}.cs`, `Application/Settings/{ReceiptNumberFormatter,StoreLogoService}.cs`, `Application/Products/ProductImageService.cs`, `Application/Audit/AuditService.cs`, `Application/Branches/BranchService.cs` |
| EF context, configs, migrations, seed | `src/LightWeightPOS.Web/Infrastructure/Data` (`AuditLogConfiguration`/`BranchConfiguration` are in `Configurations/OperationsConfigurations.cs`) |
| Identity details, options | `Infrastructure/Identity`, `Infrastructure/Options` (`StoreOptions`, `SeedOptions`); runtime password/lockout policy via `SecurityPolicyStore` + `DynamicIdentityOptions` |
| MVC controllers | `src/LightWeightPOS.Web/Web/Controllers` (JSON: `Api/CatalogApiController`, `Api/CheckoutApiController`; admin-only `AuditController`, `BranchesController`) |
| API error filter, MVC helpers | `Web/Filters/ApiExceptionFilterAttribute.cs`, `Web/Helpers` |
| View models | `src/LightWeightPOS.Web/ViewModels` |
| Razor views | `src/LightWeightPOS.Web/Views` — **project root, not `Web/Views`** (`Views/Audit`, `Views/Branches` included) |
| CSS / JS / favicon | `src/LightWeightPOS.Web/wwwroot` (`css/site.css`, `css/checkout.css`, `js/app.js`, `js/checkout.js`, `js/login.js`, `favicon.svg`; product uploads under `images/products/`, store logo under `images/brand/`) |
| Design system | `DESIGN.md` (palette/tokens/a11y rules); tokens defined in `wwwroot/css/site.css` |
| Tests | `tests/LightWeightPOS.Tests` |

## Invariants — do not break

### Checkout and money

- The browser sends **only** product IDs, quantities, discount percent, payment details and `checkoutToken`. Every price, discount, tax, total, exchange conversion, stock check and permission check is recomputed on the server by the shared `PricingEngine`. Never accept totals or unit prices from the client, and keep `quote`, `complete` and seed sales using the same engine.
- **KHR is the base currency**: product `UnitPrice`/`CostPrice` are whole riel (`decimal(18,0)`), and KHR amounts are authoritative on quotes, sales, sale items, payments and reports. USD fields are derived equivalents via `Money.ToUsd(khr, rate)` and must never drive pricing. Rounding is `MidpointRounding.AwayFromZero`: KHR whole riel (unit price rounded before extending a line), USD 2 decimals; rules live in `Application/Common/Money.cs` and `PricingEngine`.
- Prices are tax-exclusive; the global tax rate applies only to `IsTaxable` lines. Order: subtotal → discount percent of subtotal → tax on the discounted taxable base → total = subtotal − discount + tax, all in KHR; totalUsd = round(totalKhr / `ExchangeRateKhrPerUsd`, 2). Cash and KHQR accept KHR (default) or USD; card stays USD-only through `ICardPaymentGateway`.
- Discounts are order-level percent. Cashiers get a server-side rejection for any non-zero discount; Manager/Administrator are capped by `MaxManualDiscountPercent`.
- `POST /api/checkout/complete` must stay inside the serializable transaction (`ITransactionCoordinator` → `SqlServerTransactionCoordinator`; `InMemoryTransactionCoordinator` only in the dev InMemory mode). Idempotency: same `CheckoutToken` + same cashier returns the original sale with no second stock deduction or receipt number; another cashier reusing the token gets `409`. `Product.RowVersion` guards concurrent stock updates. Stock must never go negative.
- Receipt numbers come only from `IReceiptNumberGenerator` → SQL sequence `dbo.ReceiptNumberSequence` (seed sales use their own historical numbers and must not consume the sequence for today). `IReceiptNumberGenerator.NextAsync(utcNow, prefix, ct, receiptNumberFormat)` delegates formatting to `ReceiptNumberFormatter` using `StoreSettings.ReceiptNumberFormat` (default `{PREFIX}-{DATE}-{SEQ:000000}`; tokens `{PREFIX}`, `{DATE}`/`{DATE:format}`, `{SEQ}`/`{SEQ:format}`; validation requires a sequence token, max 64 format chars / 32 rendered; falls back to the default on invalid input). The SQL path supplies the authoritative sequence value; `InMemoryReceiptNumberGenerator` is only for `Database:Provider=InMemory`.
- KHQR is local only: `KhqrPayloadBuilder` builds the EMVCo-style TLV payload (CRC-16/CCITT-FALSE, poly `0x1021`, init `0xFFFF`) and `QRCoderRenderer` returns a PNG data URL. Preview is valid for 5 minutes. Payment confirmation is manual by the cashier — there is no Bakong API call or webhook. Keep ASCII sanitisation and field length limits.
- Card payments are USD-only through `ICardPaymentGateway`. The default `ManualCardTerminalGateway` is unconfigured and requires a 2–64 character terminal reference entered by the cashier. When a configured gateway is registered, `AuthorizeAsync` must be called and its provider/reference stored; declines reject the sale with nothing persisted.

### Roles and access

- `Administrator`: everything, including Settings, Users, Branches (`/Branches`) and Audit trail (`/Audit`). `Manager`: checkout, product/category management (incl. product photos), inventory, all sales, reports, discounts up to the configured cap — but not Settings, Users, Branches or Audit. `Cashier`: checkout, read-only Products, own Sales only, no discounts, no Inventory adjustments, no Reports/Settings/Users/Branches/Audit. There is no public sign-up.
- Enforce permissions server-side on every controller/action (`[Authorize(Roles = ...)]`, `Roles.Management`), not only by hiding navigation. Cashier sales queries must filter by `CashierId` in the service/query layer.
- `AccountController` must not have a class-level `[AllowAnonymous]`: only Login GET/POST, `GET /Account/Captcha`, and AccessDenied are anonymous; Logout requires authentication. Role changes and deactivation must refresh the security stamp so sessions drop within the 2-minute validation interval.
- Sign-in accepts **email or phone number**: identifiers containing `@` use `FindByEmailAsync`; otherwise phone numbers are normalized to digits and matched against a unique `ApplicationUser.PhoneNumber` (Users controller enforces uniqueness on normalized digits). Login POST validates a CAPTCHA before checking credentials (`CaptchaService` local SVG, memory-cache, single-use, 5-minute expiry, case-insensitive; `/Account/Captcha` returns `{ id, image }`); smoke tests replace `ICaptchaService` with `AlwaysValidCaptchaService` — keep that seam working.
- Password and lockout policy is **configuration-driven**, not fixed in `Program.cs`: `StoreSettings` holds `PasswordMinLength` (6–128; default 10), character-class flags, `MaxFailedLoginAttempts` (1–50; default 5) and `LockoutMinutes` (1–1440; default 5). `StoreSettingsService.GetAsync/UpdateAsync` pushes values into the singleton `SecurityPolicyStore`; `DynamicIdentityOptions` applies them live (and sets `RequiredUniqueChars = 1`, replacing the old 4-distinct-chars rule). When adding password/lockout paths, use the configured policy (not hardcoded 10/4/5) and keep `StoreSettingsService.Validate` ranges in sync.

### Reports and seeding

- Reports exclude `Voided` sales, group days/months in the store time zone (`Store:TimeZoneId`, default `Asia/Phnom_Penh`), convert local dates to half-open UTC bounds, and validate the range. Totals are computed in `ReportService` and covered by tests; keep dashboard, range report and view models consistent.
- `DbInitializer` is idempotent, deterministic (fixed `Random` seed) and opt-in via `Database:SeedOnStartup=true` + `Seed:Enabled=true`. Seed passwords come only from `Seed:AdminPassword` / `Seed:ManagerPassword` / `Seed:CashierPassword` (user-secrets or environment). Seed data: 6 categories, 33 products (including 7 coffee items) with whole-riel KHR prices/costs and seed photos under `wwwroot/images/products/seed-<sku>.png`, 3 low-stock + 2 out-of-stock, 35 days of KHR-primary sample sales ending yesterday (never today; ~38% cash KHR, 12% cash USD, 36% KHQR, 14% card USD), opening stock + chained `StockAdjustment` rows that reconcile to the final catalogue stock, plus a default "Main Branch" (`Branches` table). On an existing dev catalogue, `SeedAsync` runs `SyncSeedCatalogueAsync` (adds missing seed products and fills empty `ImagePath` without overwriting custom edits/stock). Update the integration test expectations if seed data intentionally changes.

### Audit trail, branches, product photos

- `AuditService.LogAsync` writes immutable `AuditLogs` rows and **must never break the primary operation** (it catches/logs its own failures). Log auth success/failure/lockout/invalid-CAPTCHA/inactive/logout, field-level settings changes (`SettingsUpdated`/`ReceiptFormatChanged`/`SecurityPolicyChanged`), user create/update/role/password/active changes, product photo upload/remove, and branch create/update/toggle. Controllers pass an `AuditActor` to `StoreSettingsService.UpdateAsync(input, actor, ct)` so field-level diffs are logged — keep that overloaded call. `AuditController` `/Audit` is Administrator-only and filters by category; keep `AuditCategories`/`AuditActions` constants in `Application/Audit/AuditService.cs` as the source of names.
- Branches (`Branch` entity, `BranchesController` Administrator-only, `BranchService`) are managed by administrators (`/Branches`: name 2–100 unique, optional description/address ≤255, active toggle) and function as reference/scoping records: `Product.BranchId` nullable (null = shared across branches) and `Sale.BranchId` nullable (legacy); users/cashiers are **not** assigned to branches and settings remain company-wide. `DbInitializer` seeds "Main Branch" (id 1, seeded catalogue/sample sales linked to it) and sample "Tuol Kork Branch" (id 2). Products, Inventory, Sales, Reports (dashboard + range) accept an optional `branchId` filter; checkout accepts optional `branchId` and rejects products assigned to another branch or an inactive branch. Branch-aware stock alerts include branch-owned + shared products. Keep existing service method signatures compatible via optional branch params/overloads.
- Store logo: `StoreSettings.LogoPath` (≤255, nullable, relative `images/brand/store-logo-{guid}{ext}`) managed by `StoreLogoService` (JPEG/PNG/WebP/GIF by content type **and** extension, max 2 MB, replaces/deletes previous file, remove clears path; audit via `SettingsUpdated`). Shown in Settings preview, sidebar brand mark (fallback icon) and receipt header (fallback initials) alongside the sale branch; `SalesService` receipt data includes `LogoPath` + `BranchName`. Brand uploads live under `wwwroot/images/brand/` and are **not** gitignored; don't commit QA test logos.
- Navigation visibility: desktop sidebar toggle `[data-nav-visibility]` toggles `body.nav-hidden` and persists in `localStorage` key `lwpos.nav.hidden` (restored on load); CSS is scoped to `min-width: 1081px` and the toggle is hidden ≤1080px because the off-canvas hamburger handles mobile navigation. Keep the single menu control on mobile.
- Product photos: `Product.ImagePath` (≤255, nullable) references a file under `wwwroot/images/products/`; seed products use `seed-<lowercase sku>.png` (flat vector-style PNGs committed with the repo); `ProductImageService` allows JPEG/PNG/WebP/GIF by content type **and** extension, max 2 MB, saves `product-{id}-{guid}{ext}`, deletes the previous file on replace/remove, and should only be called for Management. `Create`/`Edit` accept `IFormFile? ImageFile` (form is `multipart/form-data`) and upload after the product save; a failed upload is flashed, not fatal. `RemoveImage` is a Management POST. `CatalogProductDto.imageUrl` is presentation-only and never trusted for pricing. Uploaded files live in the web root and are **not** gitignored.

## Security rules

- No credentials, real passwords or secret connection strings in `appsettings*.json` or any committed file. Use `dotnet user-secrets --project src\LightWeightPOS.Web set "..."` or environment variables (`Section__Key`).
- Keep global `AutoValidateAntiforgeryToken`. Any JS `POST` to an API must send the hidden form token as the `RequestVerificationToken` header; HTML forms rely on the tag helper.
- API auth responses must stay `401`/`403` with content type `application/problem+json` (the cookie events in `Program.cs` pass `contentType` explicitly). Business-rule failures go through `CheckoutValidationException` → `422` `ValidationProblemDetails` with field keys; unexpected API errors via `ApiExceptionFilter` → problem details without stack traces.
- Keep the security headers/CSP in `Program.cs`: no inline `<script>`, no `eval`, no external hosts, styles self-hosted. Dynamic inline `style` attributes are the only allowed inline style usage. Add new scripts as files under `wwwroot/js` and reference them with `<script src>`.
- Build DOM in JS with `createElement`/`textContent` and `dataset` (see `checkout.js`), not `innerHTML` with server/user strings. Do not use `Html.Raw` on user-controlled data in views.
- Keep model validation and service-side validation in sync: client checks are UX only; the service/controller must reject invalid input.
- Status pages are re-executed to `/Home/StatusCode/{0}`; the action parameter is bound from the route value (`id`). `UseHsts`, HTTPS redirection and the generic error page apply outside Development — do not weaken them.

## Razor and frontend conventions

- Views live in `src/LightWeightPOS.Web/Views`; Razor view lookup breaks if they are moved under `Web/Views` (an earlier bug caught by smoke tests). `_ViewImports.cshtml` imports Audit/Branches/Domain entities.
- `wwwroot/js/checkout.js` reads the IDs/data attributes rendered in `Views/Checkout/Index.cshtml`; keep both in sync.
- Preserve POS JS behaviours: regenerate/retain `checkoutToken` only per the idempotency rules; regenerate or invalidate the quote after any cart/discount/payment-method/currency change; clear and ignore stale in-flight KHQR previews (`qrSeq`/`requestKey` guards); block Complete until the fresh quote matches the cart ("Waiting for the cart total"); reset state after a completed sale. `state.carts` holds **multiple open carts**, each with its own `cart` Map and `discountPercent`; call `saveActiveCartState()` before switching/adding/closing/mutating carts, and when switching carts invalidate quote/token/QR (`#cart-tabs` is the DOM seam). The tax summary row is hidden when tax is 0 (`#summary-tax-row`; same in Sales details).
- `wwwroot/js/app.js`: sidebar sections are collapsible with state persisted in `localStorage` key `lwpos.nav.collapsed`; settings includes a client-side receipt-format preview (`data-receipt-format-input`/`data-receipt-format-preview`). `wwwroot/js/login.js` refreshes the CAPTCHA via `GET /Account/Captcha` and updates `CaptchaId`; the server issues a fresh challenge on every validation failure (`ApplyNewCaptcha` removes stale `ModelState` entries).
- Checkout product cards show `product.imageUrl` when present (96×96 `img`, `alt=""`) and fall back to the box icon; product index/details and the edit form show `Product.ImagePath` thumbnails/current photo.
- Styling is custom CSS with the existing palette (warm paper, forest green, papaya accent), inline SVG sprite icons in `Views/Shared/_SvgSprite.cshtml`/`_Icon.cshtml` (added: building, activity, image), system font stack, responsive desktop/tablet/mobile layouts and accessible labels/focus handling. Follow `DESIGN.md` (tokens in `site.css`, 44px touch targets, reduced-motion support, no raw hex in views). No frameworks, no remote fonts/icons/CDNs.
- There is no JS build step; run `node --check` after editing JS (including `login.js`).

## EF Core and migrations

- Change entities/configurations first, then generate a migration with the `dotnet ef migrations add` command above. Do not hand-edit generated migrations unless reviewing a concrete defect, and never delete or rename the model snapshot. Review generated migrations for the receipt sequence, `rowversion`, unique indexes (`Sales.CheckoutToken`, `Sales.ReceiptNumber`, `Payments.SaleId`, `Products.Sku`, `Products.Barcode`, `Categories.Name`, `Branches.Name`), decimal precisions, `AuditLogs`/`Branches` columns/indexes and delete behaviours. Latest migration is `20261231021824_AddBranchScopingAndStoreLogo` (adds `Products.BranchId`, `Sales.BranchId`, `StoreSettings.LogoPath` and branch indexes; follows `20261230043559_PosFeatureExpansion` which added `AuditLogs`, `Branches`, `Products.ImagePath`, `StoreSettings.ReceiptNumberFormat` and security-policy columns); `dotnet ef migrations has-pending-model-changes` currently reports no pending changes.
- Keep money as `decimal`; do not switch to `double`/`float`.
- `Database:Provider=InMemory` swaps `ApplicationDbContext` to EF InMemory and registers `InMemoryTransactionCoordinator` + `InMemoryReceiptNumberGenerator` (dev/test only; `EnsureCreatedAsync` instead of migrations, `InMemory` package is referenced by the web project too). A non-empty `ConnectionStrings:DefaultConnection` is still validated before this branch, so use the Development profile/defaults; never ship InMemory to production. The normal SQL path remains SQL Server + `MigrateAsync` + sequence.
- Migrations can be applied here against SQL Server Express with the `dotnet ef database update` command above (Development config, database `BoreyMartPos`). The dev database was created and seeded this way; re-create/re-seed it after schema or seed changes by dropping `BoreyMartPos` (via `dotnet ef database drop --force`) and running the app or `database update` + Development startup again. `KhrBaseCurrency` renames/interprets legacy USD columns as KHR rather than converting historical rows, so always drop/re-seed an existing pre-KHR dev database.

## Tests

- `tests/LightWeightPOS.Tests` — 119 tests, all passing; zero build warnings is the baseline.
  - `PricingEngineTests.cs`, `KhqrPayloadBuilderTests.cs`, `TimeZoneHelperTests.cs`, `StoreSettingsServiceTests.cs`, `ReportServiceTests.cs`, `ReceiptNumberFormatterTests.cs`, `StoreLogoServiceTests.cs`: unit rules (receipt templates/security-policy validation, logo upload validation/replace/remove, branch-aware reports and branches in checkout).
  - `CheckoutServiceTests.cs`: quoting, permissions, idempotency, stock failures, cash/KHQR/card, gateway behavior.
  - `WebAppSmokeTests.cs`: boots the real `Program` pipeline via `PosAppFactory` (InMemory provider, no-op transaction coordinator, fake receipt generator/QR/card, `AlwaysValidCaptchaService`, real startup seeding, smoke seed users/password) and exercises login/logout, lockout, antiforgery, role redirects, API problem+json, quote/complete/retry, stock deduction, sales views, reports, settings/users denial.
  - `TestFakes.cs`: `FixedTimeProvider`, `FixedReceiptNumberGenerator` (now formats via `ReceiptNumberFormatter`), `NoOpTransactionCoordinator`, `FakeQrCodeRenderer`, `FakeCardPaymentGateway`, `AlwaysValidCaptchaService`, `TestOptions.Store("UTC")`.
- Run the full suite before handing work back. Add unit tests next to the area you change; change `TestFakes` only when a new dependency needs a test double. Tests must not need a real database or network. Use `Assert` from xUnit and keep time deterministic via `FixedTimeProvider`/UTC store option. Smoke tests sign in without reading CAPTCHA images — keep `ICaptchaService` replaceable.

## Generated files and workspace hygiene

- `opencode.json` configures the local MCP server `document-generator` (`cmd /c npx --yes document-generator-mcp@1.0.9`); `generated_documents/` is its ignored output. Earlier generated README documents are local-only — do not commit them.
- `bin/`, `obj/`, `TestResults/`, logs, certificates, `.env` and `appsettings.Local.json` stay ignored. **Product uploads under `wwwroot/images/products/` are not ignored**, and `pictures/` can contain sample source images — don't commit test uploads accidentally.
- `DESIGN.md` is the visual/UX reference (tokens/a11y/touch targets); keep it and `wwwroot/css/site.css` consistent when changing the UI.
- Update `README.md` whenever setup, business rules, seed data, permissions or verification steps change, and keep `AGENTS.md` consistent with it. Remember README currently lags the feature expansion above. Do not duplicate the full README here.
- Be explicit about what was verified in this environment versus what still needs a live browser run.
