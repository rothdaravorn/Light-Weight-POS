# Borey Mart — Light-Weight POS

A complete, secure, responsive point-of-sale web application for a neighborhood mart, built with **ASP.NET Core MVC (.NET 11)**, **SQL Server + EF Core 11**, **ASP.NET Core Identity**, and plain Razor views + vanilla JavaScript. It runs with **no external APIs, CDNs, web fonts or remote assets** — every style, script, icon, and QR image is served locally.

Core capabilities:

- **Checkout** — search or scan products by name/SKU/barcode, cart with quantity editing/removal and stock caps, server-computed pricing, cash (KHR or USD), dynamic KHQR (local EMVCo payload + locally rendered PNG QR), and card payment, with printable receipts.
- **Products & Categories** — create/edit/deactivate products with SKU, barcode, category, KHR price, cost, taxability, stock, reorder threshold; category management (USD equivalents are shown for reference).
- **Inventory** — stock adjustments with reason, note, timestamp and user audit trail; low-stock and out-of-stock views.
- **Sales** — searchable history and receipt details; cashiers see only their own sales, managers/administrators see all.
- **Reports** — manager dashboard (today, month, 14-day and 12-month trends, top 10 items, payment mix, stock alerts) and date-range reports with daily rows.
- **Settings & Users** — store profile, tax rate, KHR exchange rate, discount cap, receipt prefix/footer, KHQR merchant configuration, and administrator-only user management (roles, lockout, deactivation).
- **Dual currency** — KHR is the base currency for product prices and all stored sale/payment totals (whole riel); USD equivalents are derived from the configured exchange rate and rounded to cents. Customers can pay in KHR or USD.

---

## Contents

1. [Architecture](#architecture)
2. [Project structure](#project-structure)
3. [Business rules](#business-rules)
4. [Roles and permissions](#roles-and-permissions)
5. [Prerequisites](#prerequisites)
6. [Configuration and secrets](#configuration-and-secrets)
7. [Database setup: SQL Server, migrations, seed data](#database-setup-sql-server-migrations-seed-data)
8. [Build, test and run](#build-test-and-run)
9. [NuGet packages and why they are used](#nuget-packages-and-why-they-are-used)
10. [Security notes](#security-notes)
11. [Test suite](#test-suite)
12. [Manual verification checklist](#manual-verification-checklist)
13. [Integration assumptions and future work](#integration-assumptions-and-future-work)
14. [Verification notes for this workspace](#verification-notes-for-this-workspace)

---

## Architecture

The solution is a single ASP.NET Core MVC web project plus an xUnit test project, split into layers by folder and namespace.

| Layer | Location | Responsibility |
|---|---|---|
| **Domain** | `src/LightWeightPOS.Web/Domain` | Entities (`Product`, `Category`, `Sale`, `SaleItem`, `Payment`, `StockAdjustment`, `StoreSettings`, `ApplicationUser`), enums and `Roles`. No persistence or UI concerns. |
| **Application** | `src/LightWeightPOS.Web/Application` | Business services and DTOs: `PricingEngine`, `CheckoutService`, `KhqrPayloadBuilder`, `CatalogService`, `ProductService`, `CategoryService`, `InventoryService`, `SalesService`, `ReportService`, `StoreSettingsService`, `Money`, `TimeZoneHelper`, payment abstractions. Services depend on `ApplicationDbContext` and small interfaces. |
| **Infrastructure** | `src/LightWeightPOS.Web/Infrastructure` | EF Core `ApplicationDbContext`, entity configurations, the initial migration, `DbInitializer` (dev seeding), options classes, and the Identity claims principal factory. |
| **Web (MVC)** | `src/LightWeightPOS.Web/Web` + `Views` + `wwwroot` + `ViewModels` | Razor views (server-rendered, model-bound), MVC controllers, the JSON checkout/catalog APIs, view models, filters (`ApiExceptionFilter`), helpers (`AppController`, `Display`), CSS/JS. |
| **Composition root** | `src/LightWeightPOS.Web/Program.cs` | Configuration binding, DI registration, Identity/cookie/auth setup, antiforgery, JSON options, security headers/CSP, startup migrate/seed switches, middleware pipeline, routing. |

### Key request flows

**Page requests** follow classic MVC: route → `[Authorize]` controller action → application service → `ApplicationDbContext` → Razor view. Forms post back with `AutoValidateAntiforgeryToken` applied globally.

**Checkout** uses three JSON endpoints (all `[Authorize]`, `[AutoValidateAntiforgeryToken]`, `[ApiController]`, `ApiExceptionFilter`):

| Endpoint | Purpose |
|---|---|
| `POST /api/checkout/quote` | Re-prices the cart from database prices/settings on every change. |
| `POST /api/checkout/qr-preview` | Returns a 5-minute dynamic KHQR payload, PNG data URL, bill number and expiry. |
| `POST /api/checkout/complete` | Atomically records the sale, items, payment, stock update and stock movement in a serializable transaction. |
| `GET /api/catalog` | Returns active products (with stock status) and categories for the POS terminal. |

The browser sends only **product IDs, quantities, discount percent, payment choice and the idempotency token**. Prices, tax, exchange rate, stock checks, discount permission and totals are always recomputed on the server by the shared `PricingEngine` — the same code used for quotes, completion and development seed sales: 

1. `quote` validates the cart, loads active products, checks stock, and returns the priced quote. Nothing is persisted.
2. `complete` re-validates and re-prices the same cart (it never trusts a previous quote), validates the payment details, draws a receipt number from the SQL sequence, then commits inside a `Serializable` transaction. `Product.RowVersion` (`rowversion`) guards concurrent stock updates; `CheckoutToken` has a unique index so a network retry with the same token returns the original sale instead of charging twice.
3. The JS terminal creates a UUID `checkoutToken` per sale, keeps it across retries, and regenerates it only after a completed sale or a 409 token collision.

**Receipt numbers** come from `IReceiptNumberGenerator` → `SqlReceiptNumberGenerator`, which executes `SELECT NEXT VALUE FOR dbo.[ReceiptNumberSequence]` and formats `{PREFIX}-{local yyyyMMdd}-{seq:000000}` using the store time zone. The seed creates historical sample sales with their own receipt numbers and does not consume the sequence, so the first real sale of the day is cleanly numbered `…-000001`.

**KHQR** is produced entirely locally. `KhqrPayloadBuilder` writes an EMVCo-style TLV payload (payload format `01`, dynamic point of initiation `12`, Bakong account in tag `29` sub-tag `00`, MCC `52`, currency `53` = `840`/`116`, amount `54`, country `58` = `KH`, merchant name `59`, city `60`, additional data `62` with bill/mobile/store/terminal sub-tags, creation/expiry timestamps `99`, and CRC `63`). The checksum is **CRC-16/CCITT-FALSE** (polynomial `0x1021`, initial value `0xFFFF`). `QRCoderRenderer` renders the payload to a PNG data URL, so the browser never calls an external QR service. The QR preview expires after five minutes; checkout records the QR payload, bill number and amount on the payment row. **Payment confirmation is manual by the cashier** (there is no Bakong verification call in this build).

**Dual currency.** `Money` centralises rounding: KHR to whole riel, USD to 2 decimals, both away from zero. Products are priced in whole KHR and pricing/totals are computed in KHR. Line totals use the rounded whole-riel unit price. Each sale stores KHR totals plus USD equivalents (`round(totalKhr / ExchangeRateKhrPerUsd, 2)` at the rate captured at sale time).

**Reports** load completed sales within the UTC bounds corresponding to the store's local time zone (`Store:TimeZoneId`, default `Asia/Phnom_Penh`) and aggregate in memory into daily/monthly points, top items by quantity/gross, payment mix (with USD vs KHR cash split), and stock alerts. Voided sales are excluded. Date-range queries are validated (start ≤ end, at most 366 inclusive days).

**API errors** are consistent: automatic model-validation `400` problem details, business-rule `CheckoutValidationException` → `422` `ValidationProblemDetails` with field keys (e.g. `items`, `discountPercent`, `payment.tenderedAmount`, `payment.cardReference`, `payment.qrBillNumber`, `checkoutToken`), concurrency/token conflicts → `409`, unauthenticated → `401` `application/problem+json`, forbidden → `403`, unexpected → `500` problem details.

---

## Project structure

```text
Light_Weight_POS/
├─ LightWeightPOS.sln                  # Web + test projects
├─ Directory.Build.props               # Nullable, implicit usings, latest C#, shared settings
├─ dotnet-tools.json                   # Local dotnet-ef 11.0.1 tool manifest
├─ .gitignore
├─ README.md
├─ src/
│  └─ LightWeightPOS.Web/
│     ├─ LightWeightPOS.Web.csproj
│     ├─ Program.cs                    # Composition root + middleware pipeline
│     ├─ appsettings.json              # Non-secret defaults; empty connection string; switches off
│     ├─ appsettings.Development.json  # SQL Server Express connection string, dev seed emails, switches on
│     ├─ Properties/launchSettings.json
│     ├─ Domain/
│     │  ├─ Entities/                  # Product, Category, Sale, SaleItem, Payment, StockAdjustment, StoreSettings, ApplicationUser
│     │  └─ Enums/Enums.cs             # PaymentMethod, CurrencyCode, PaymentStatus, SaleStatus
│     ├─ Application/
│     │  ├─ Catalog/                   # POS catalog query
│     │  ├─ Categories/                # Category management
│     │  ├─ Checkout/                  # PricingEngine, CheckoutService, KhqrPayloadBuilder, CheckoutDtos, CheckoutInfrastructure
│     │  ├─ Common/                    # Money, TimeZoneHelper, OperationResult, PagedResult
│     │  ├─ Inventory/                 # Stock queries and adjustments
│     │  ├─ Payments/Payments.cs       # IQrCodeRenderer/QRCoderRenderer, ICardPaymentGateway/ManualCardTerminalGateway
│     │  ├─ Products/                  # Product management
│     │  ├─ Reports/                   # Dashboard and date-range reporting
│     │  ├─ Sales/                     # Sales history and details
│     │  └─ Settings/                  # Store settings, validation, defaults
│     ├─ Infrastructure/
│     │  ├─ Data/
│     │  │  ├─ ApplicationDbContext.cs
│     │  │  ├─ DbInitializer.cs        # Idempotent dev seed: roles, users, settings, catalog, sample sales
│     │  │  ├─ Configurations/         # EF Core entity mappings and indexes
│     │  │  └─ Migrations/             # InitialCreate, KhrBaseCurrency + snapshot
│     │  ├─ Identity/ApplicationUserClaimsPrincipalFactory.cs
│     │  └─ Options/                   # StoreOptions, SeedOptions
│     ├─ ViewModels/                   # MVC form/list/report view models
│     ├─ Web/
│     │  ├─ Controllers/               # Account, Home, Checkout, Products, Categories, Inventory, Sales, Reports, Settings, Users
│     │  │  └─ Api/                    # CatalogApiController, CheckoutApiController
│     │  ├─ Filters/ApiExceptionFilterAttribute.cs
│     │  └─ Helpers/                   # AppController (shared MVC helpers), Display
│     ├─ Views/                        # Razor views: Account, Categories, Checkout, Home, Inventory, Products, Reports, Sales, Settings, Shared, Users
│     └─ wwwroot/
│        ├─ css/site.css, css/checkout.css
│        ├─ js/app.js                  # Navigation, dialogs, confirmations, print helpers
│        ├─ js/checkout.js             # POS terminal logic (cart, quotes, payments, KHQR, receipt dialog)
│        └─ favicon.svg
└─ tests/
   └─ LightWeightPOS.Tests/
      ├─ LightWeightPOS.Tests.csproj
      ├─ NuGet.config                   # Pins nuget.org as package source for reproducible restore
      ├─ TestFakes.cs                   # Fixed clock, receipt generator, no-op transaction coordinator, fake QR/card gateway
      ├─ PricingEngineTests.cs
      ├─ KhqrPayloadBuilderTests.cs
      ├─ TimeZoneHelperTests.cs
      ├─ StoreSettingsServiceTests.cs
      ├─ CheckoutServiceTests.cs
      ├─ ReportServiceTests.cs
      └─ WebAppSmokeTests.cs            # WebApplicationFactory integration tests through the real pipeline
```

> Razor views must live in `src/LightWeightPOS.Web/Views` (the project root) so compiled view identifiers match MVC's `/Views/...` lookup. Keeping them under `Web/Views` caused "view not found" at runtime; this was caught by the integration tests and fixed.

### Data model relationships

- `Category 1 ── * Product` (restrict delete; category has unique name).
- `Product 1 ── * SaleItem` (restrict delete; sale items keep snapshots of name, SKU, barcode, unit price, taxability so history does not change when products are edited).
- `Sale 1 ── * SaleItem` (cascade), `Sale 1 ── 1 Payment` (cascade, unique `SaleId`), `Sale * ── 1 ApplicationUser Cashier` (restrict).
- `Product 1 ── * StockAdjustment`, `ApplicationUser 1 ── * StockAdjustment` (restrict); adjustments are the audit trail for opening stock, sales (−qty) and manual corrections.
- `StoreSettings` is a singleton row (`Id = 1`), not identity-generated; it also stores `LogoPath` (relative `images/brand/...` or null), receipt number format and the configurable password/lockout policy.
- `Branch 1 ... * Product` (optional `Product.BranchId`; null means the product is shared across all branches) and `Branch 1 ... * Sale` (optional `Sale.BranchId`; legacy/unassigned sales are excluded only when a branch filter is applied). Branch deletion/restriction follows the history-safe `Restrict` convention; branches are managed by administrators on `/Branches`.
- `AuditLog` rows are immutable operation records written through `AuditService` (login events, settings/user/product-photo/branch changes); administrators view them at `/Audit`.
- Unique indexes: `Products.Sku`, `Products.Barcode`, `Categories.Name`, `Branches.Name`, `Sales.ReceiptNumber`, `Sales.CheckoutToken`, `Payments.SaleId`; query indexes on `Sales(Status, CreatedAtUtc)`, `Sales(CreatedAtUtc)`, `Sales(BranchId, CreatedAtUtc)`, `Payments(PaidAtUtc)`, `Payments(Method)`, `Products(IsActive, StockQuantity, ReorderThreshold)`, `Products(BranchId)`, etc.

---

## Business rules

### Pricing

All product prices and computed totals are **KHR** (base currency, whole riel). USD amounts are derived equivalents rounded to 2 decimals. Rounding is **away from zero** (`MidpointRounding.AwayFromZero`).

For each cart line (quantity 1–999 per line; duplicate product lines are merged):

```text
unitPrice       = round(unitPriceKhr, 0)                     // whole riel
lineTotal       = unitPrice × quantity                       // KHR
subtotal        = Σ lineTotal                                // KHR
discount        = round(subtotal × discountPercent / 100, 0)
taxableSubtotal = Σ lineTotal where product.IsTaxable
tax             = round(taxableSubtotal × (1 − discountPercent / 100) × taxRatePercent / 100, 0)
totalKhr        = subtotal − discount + tax
totalUsd        = round(totalKhr / exchangeRateKhrPerUsd, 2)
```

- Prices are **tax-exclusive**; the store tax rate (seed 10%) applies only to products flagged `IsTaxable`. Non-taxable goods (e.g. fresh produce and eggs in the seed) are still discountable as part of the order but attract no tax.
- Discount is an **order-level percent** (0–100), limited for checkout to `MaxManualDiscountPercent` (seed 30%). Cashiers cannot apply discounts at all (server rejects any non-zero discount from a cashier).
- The quote returns `subtotalKhr`, `discountPercent`, `discountTotalKhr`, `taxRatePercent`, `taxTotalKhr`, `totalKhr`, `exchangeRateKhrPerUsd`, the derived USD equivalents (`subtotalUsd`, `discountTotalUsd`, `taxTotalUsd`, `totalUsd`), and per-line details (`unitPriceKhr`, `unitPriceUsd`, `lineTotalKhr`, `lineTotalUsd`, current stock).

### Payments

| Method | Currency | Rules |
|---|---|---|
| **Cash** | KHR (default) | `tenderedAmount` must be ≥ `totalKhr` and ≤ 1,000,000,000, in whole riel. Change = tendered − totalKhr; `changeAmountUsd = round(changeKhr / exchangeRate, 2)`. |
| **Cash** | USD | `tenderedAmount` must be ≥ `totalUsd` and ≤ 1,000,000,000, at most 2 decimals. Change = tendered − totalUsd (USD); `changeAmountKhr = round(changeUsd × exchangeRate, 0)` is stored as the KHR equivalent. |
| **KHQR** | KHR (default) or USD | Only when `KhqrEnabled`. KHR amount is whole riel; USD amount has 2 decimals. Requires KHQR configuration (Bakong account, merchant name, city, MCC). Bill number optional — one is generated (`{PREFIX}{yyMMddHHmmss}{100–999}`); supplied bill numbers must match `^[A-Za-z0-9-]{4,25}$`. Server rebuilds the payload at completion for the authoritative total. Cashier confirms the customer's payment manually. |
| **Card** | USD | Only USD (charged through the card gateway using the USD equivalent of the KHR total). With the default **manual terminal** gateway (`IsConfigured = false`), the cashier enters the terminal's approval/reference code (2–64 characters, stored trimmed). `CheckoutService` does not call the gateway. When a configured `ICardPaymentGateway` is registered, `CheckoutService` calls `AuthorizeAsync` and records the gateway's provider and reference; a decline rejects the sale with `payment.cardReference` and nothing is persisted. |

At completion the payment row stores method, provider label, status `Captured`, currency, revenue amount in KHR and USD (`amountKhr`/`amountUsd`), amount tendered in the payment currency, change (in payment currency plus `changeAmountKhr`/`changeAmountUsd`), exchange rate, paid-at timestamp, plus QR payload or external reference.

### Validation and consistency

- Stock is checked during quote and again inside the completion transaction. Requesting more than on-hand, inactive products, unknown products, empty carts, zero/negative/over-999 quantities, more than 100 lines, or invalid discounts produces `422` errors; stock messages name each affected product.
- Completion wraps sale + items + payment + product stock update + `StockAdjustment` rows in `SqlServerTransactionCoordinator.ExecuteAsync` (`BeginTransactionAsync(IsolationLevel.Serializable)`); failures roll back everything.
- A completed sale's `StockAdjustment` reason is `Sale {ReceiptNumber}`, with before/after quantities and the cashier as the adjusting user.
- Idempotency: the same `CheckoutToken` + same cashier returns the original sale response (no new receipt number, no second stock deduction). The same token used by a different cashier returns `409` with key `checkoutToken`. `DbUpdateConcurrencyException` / duplicate-token `DbUpdateException` are handled as conflict/retry semantics. Tokens must be non-empty GUIDs.

### Store settings

Editable by administrators on **Settings** and validated server-side (`StoreSettingsService.Validate`):

- Store name (required, ≤ 100), address (≤ 200), phone (≤ 30), receipt footer (≤ 160), receipt prefix (normalised to 2–4 letters, uppercased; default `BM`).
- **Store logo** (optional): uploaded/removed via `StoreLogoService` (JPG/PNG/WebP/GIF by content type and extension, ≤ 2 MB), stored as `images/brand/store-logo-{guid}{ext}` and surfaced in Settings preview, the sidebar brand mark, and receipt headers. Removing or replacing deletes the old file; audit records `SettingsUpdated`.
- Receipt number format (max 64 chars, must include a sequence token; default `{PREFIX}-{DATE}-{SEQ:000000}`), with live client-side preview.
- Tax rate 0–100%; exchange rate 1–100,000 KHR per USD (4 decimals); max manual discount 0–100%.
- KHQR: enable switch, Bakong account ID (required ≤ 64 when enabled; trimmed, normalised to lowercase), merchant name (required when enabled, printable ASCII ≤ 25), city (required when enabled, ≤ 15), mobile number (optional, ≤ 25, digits/`+`/`-`/space), store label (≤ 25), terminal label (≤ 25), MCC (4 digits). Optional KHQR text fields are sanitised to printable ASCII for the payload.
- **Security policy**: minimum password length 6–128 (default 10), required character classes, `MaxFailedLoginAttempts` 1–50 (default 5), `LockoutMinutes` 1–1440 (default 5). Updates apply live through `SecurityPolicyStore`/`DynamicIdentityOptions` and are audited (`SecurityPolicyChanged`).

### Branches

Branches are reference records managed by administrators (`/Branches`: name 2–100 unique, optional description/address ≤ 255, active toggle) and are now linked to products and sales:

- `Product.BranchId` nullable: null means shared across all branches; a branch sees its own products plus shared ones.
- `/Checkout` lets the cashier pick an active branch (`#checkout-branch`); the catalog is limited to that branch/shared products, and `Quote`/`PreviewQr`/`Complete` reject products belonging to another branch (or an inactive branch). The completed `Sale.BranchId` records the selling branch. Changing the branch resets the cart's quote/token/QR state and reloads the catalog.
- Products, Inventory, Sales and Reports (Dashboard and Date-range) accept a `branchId` filter; Inventory/Sales show a Branch column, Reports show the selected branch name, and stock-alert counts respect the branch filter. With no branch selected, reports cover all sales and all products.
- Branches are not yet linked to users/cashiers or settings (settings remain company-wide).

---

## Roles and permissions

Roles: **Administrator**, **Manager**, **Cashier**. Accounts are created only by an administrator — there is no public sign-up. Deactivating a user or changing their role refreshes the security stamp, so existing sessions are invalidated within the 2-minute security-stamp validation interval; inactive users cannot sign in. Sign-in accepts **email or phone number** (identifiers containing `@` use email; otherwise digits are matched against the unique normalized phone number) and requires a local SVG CAPTCHA (`GET /Account/Captcha`, single-use, 5-minute expiry). Passwords and lockout follow the configured `StoreSettings` policy rather than hardcoded values.

| Area | Administrator | Manager | Cashier |
|---|---|---|---|
| Checkout terminal | ✔ | ✔ | ✔ |
| Manual discount at checkout | ✔ up to configured max | ✔ up to configured max | ✘ (server-enforced) |
| Products list/details | ✔ | ✔ | ✔ (read-only) |
| Create / edit / deactivate products, manage categories | ✔ | ✔ | ✘ |
| Cost price visibility | ✔ | ✔ | hidden in product UI |
| Inventory list, adjustments, low-stock views | ✔ | ✔ | ✘ |
| Sales history and receipt details | ✔ all sales | ✔ all sales | ✔ own sales only |
| Reports (dashboard, date range) | ✔ | ✔ | ✘ |
| Store settings (incl. KHQR, tax, FX, discount cap) | ✔ | ✘ | ✘ |
| Users (create, edit, role, lockout, activate/deactivate) | ✔ | ✘ | ✘ |
| Branches (`/Branches` reference management) | ✔ | ✘ | ✘ |
| Audit trail (`/Audit`) | ✔ | ✘ | ✘ |
| Branch filters on Products/Inventory/Sales/Reports | ✔ | ✔ | ✔ (Sales own only) |

Landing page after sign-in: Administrator/Manager → `/Reports`; Cashier → `/Checkout`. Unauthorized page requests redirect to `/Account/AccessDenied`; unauthorized API requests get `403` `application/problem+json`. Desktop sidebar has a **Hide menu / Show menu** toggle persisted in `localStorage` (`lwpos.nav.hidden`); it is hidden at ≤1080px where the off-canvas hamburger is used.

---

## Prerequisites

- **.NET SDK 11** (this workspace built with 11.0.101; target framework `net11.0`).
- **SQL Server** — the Development configuration targets SQL Server Express on `localhost\SQLEXPRESS` (database `BoreyMartPos`). Any of SQL Server Express/Developer/Standard, SQL Server LocalDB, or a remote SQL Server instance works; adjust `ConnectionStrings:DefaultConnection` in Development if your instance or database name differs. The migration targets SQL Server (`rowversion`, sequences, `datetime2`, `decimal`).
- The **`dotnet-ef` 11.0.1** local tool is pinned in `dotnet-tools.json`; restore it with `dotnet tool restore` (no global install needed).
- Optional: a browser and `node` for JS syntax checks.

> In this sandbox the local `dotnet` on `PATH` was runtime-only; commands below assume the .NET 11 SDK is on `PATH`. If you use a user-local install like this workspace, prepend it (PowerShell): `$env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"`.

---

## Configuration and secrets

`appsettings.json` holds safe defaults and empty secrets. `appsettings.Development.json` supplies the SQL Server Express connection string (`localhost\SQLEXPRESS`, database `BoreyMartPos`), development seed emails and turns startup migrate/seed on. **No passwords are stored in any file.**

| Key | Meaning | Default / dev value |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | SQL Server connection string | Empty in base; SQL Server Express `Server=localhost\SQLEXPRESS;Database=BoreyMartPos;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True` in Development |
| `Database:MigrateOnStartup` | Apply EF migrations when the app starts | `false` base, `true` Development |
| `Database:SeedOnStartup` | Run `DbInitializer.SeedAsync` when the app starts | `false` base, `true` Development |
| `Store:TimeZoneId` | IANA (or Windows) time zone for business dates, reports and receipt date stamps | `Asia/Phnom_Penh` (fails fast at startup if invalid) |
| `Seed:Enabled` | Master switch for seeding | `false` base, `true` Development |
| `Seed:IncludeSampleSales` | Generate deterministic sample sales history (previous 35 days, excluding today) | `true` |
| `Seed:AdminEmail` / `Seed:ManagerEmail` / `Seed:CashierEmail` | Seed account emails | Empty in base; `admin@lightweightpos.local`, `manager@lightweightpos.local`, `cashier@lightweightpos.local` in Development |
| `Seed:AdminFullName` / `Seed:ManagerFullName` / `Seed:CashierFullName` | Display names | `Light Weight Mart Administrator`, `Dara Sok`, `Sophea Chan` |
| `Seed:AdminPassword` / `Seed:ManagerPassword` / `Seed:CashierPassword` | Initial passwords | **Empty — must be supplied via user-secrets or environment variables** |

### Supplying passwords (required for first Development run)

From the repository root:

```powershell
dotnet user-secrets set "Seed:AdminPassword"   "<strong-password>" --project src\LightWeightPOS.Web
dotnet user-secrets set "Seed:ManagerPassword" "<strong-password>" --project src\LightWeightPOS.Web
dotnet user-secrets set "Seed:CashierPassword" "<strong-password>" --project src\LightWeightPOS.Web
```

The web project's `UserSecretsId` is `lightweight-pos-borey-mart-2026`. In CI or containers, use environment variables instead (`Seed__AdminPassword`, `Seed__ManagerPassword`, `Seed__CashierPassword`, and `ConnectionStrings__DefaultConnection`). Identity requires 10+ characters with upper, lower, digit, non-alphanumeric and at least 4 distinct characters. Seeding fails with a clear message if a password is missing.

To connect to a different SQL Server instance (for example LocalDB or a named instance on another machine), override the connection string with user-secrets or the `ConnectionStrings__DefaultConnection` environment variable:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\MSSQLLocalDB;Database=BoreyMartPos;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true" --project src\LightWeightPOS.Web
```

> `Server=(localdb)\SQLEXPRESS` is not a valid instance name (LocalDB instances are addressed as `(localdb)\<instance>`, e.g. `(localdb)\MSSQLLocalDB`; a SQL Server Express service is addressed as `localhost\SQLEXPRESS` or `.\SQLEXPRESS`). A wrong server name leaves the app running but every database-backed API fails, which shows up in the POS as **"Couldn't load products"**.

### Production notes

- Keep `Database:MigrateOnStartup` and `Database:SeedOnStartup` `false` (the defaults in `appsettings.json`). Apply migrations with `dotnet ef database update` or an idempotent script (below). If you deliberately seed a production database once, set `Database:SeedOnStartup=true` and `Seed:Enabled=true` for that run, supply the passwords via environment variables, then turn both off.
- Set `ASPNETCORE_ENVIRONMENT=Production`, terminate TLS at the app or a reverse proxy (forwarded headers), and rely on HSTS + HTTPS redirection (already enabled outside Development). Never put credentials in `appsettings*.json`.

---

## Database setup: SQL Server, migrations, seed data

### 1. Restore the local EF tool

```powershell
dotnet tool restore
dotnet ef --version      # 11.0.1
```

### 2. Create / update the database

**Option A — let the Development host migrate and seed on start (default dev settings):**

Setting `Database:MigrateOnStartup=true` and `Database:SeedOnStartup=true` (as in `appsettings.Development.json`) applies the migration and seeds on `dotnet run`. Supply seed passwords first.

**Option B — apply the migration explicitly (recommended for non-dev or when startup flags are off):**

```powershell
# from the repository root; the startup project supplies the connection string
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:Database__MigrateOnStartup = "false"
$env:Database__SeedOnStartup = "false"
dotnet ef database update --project src\LightWeightPOS.Web --startup-project src\LightWeightPOS.Web
```

**Option C — generate an idempotent SQL script** for a DBA to review/run:

```powershell
New-Item -ItemType Directory -Force artifacts | Out-Null
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet ef migrations script --idempotent --project src\LightWeightPOS.Web --startup-project src\LightWeightPOS.Web --output artifacts\boreymart-pos.sql
```

### What the migrations create

`20261226014606_InitialCreate.cs` creates the schema:

- The `dbo.ReceiptNumberSequence` SQL sequence (start 1, increment 1).
- Identity tables: `AspNetUsers` (plus `FullName`, `IsActive`, `CreatedAtUtc`), `AspNetRoles`, `AspNetUserRoles`, `AspNetUserClaims`, `AspNetRoleClaims`, `AspNetUserLogins`, `AspNetUserTokens`.
- `Categories`, `Products` (with `RowVersion rowversion`, unique indexes on `Sku` and `Barcode`, stock/reorder index), `StoreSettings`, `Sales` (unique `ReceiptNumber` and `CheckoutToken`, status/date indexes), `SaleItems`, `Payments` (unique `SaleId`, method/paid-at indexes), `StockAdjustments`.
- Money columns as `decimal(18,2)` (rates `decimal(18,4)`); percentages `decimal(5,2)`; timestamps `datetime2`; string lengths enforced. Foreign keys use `Restrict` for history/audit tables and `Cascade` for sale-owned rows.

`20261228062006_KhrBaseCurrency.cs` switches the base currency to KHR: product `UnitPrice`/`CostPrice` become whole-riel `decimal(18,0)`; `SaleItems.UnitPriceKhr`/`LineTotalKhr`; `Sales.SubtotalKhr`/`DiscountTotalKhr`/`TaxTotalKhr` alongside existing KHR total and USD equivalent columns; `Payments.AmountKhr`/`ChangeAmountKhr`. This migration renames/reinterprets legacy USD columns rather than converting historical values, so a database created before this migration should be dropped and re-seeded (or migrated with custom data conversion) — the Development workflow below recreates it.

`20261230043559_PosFeatureExpansion.cs` adds `AuditLogs`, `Branches`, `Products.ImagePath`, `StoreSettings.ReceiptNumberFormat` and the security-policy columns. `20261231021824_AddBranchScopingAndStoreLogo.cs` adds `Products.BranchId`, `Sales.BranchId`, `StoreSettings.LogoPath`, their indexes/FKs, and the branch-scoped query indexes.

The app can also run on EF InMemory in Development (`Database:Provider=InMemory`), which uses `EnsureCreated` and in-memory transaction/receipt-generator implementations; this is dev/test-only. Clear `$env:Database__Provider` before running `dotnet ef` commands.

To regenerate the migration after model changes:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"; $env:Database__MigrateOnStartup = "false"; $env:Database__SeedOnStartup = "false"
dotnet ef migrations add <Name> --project src\LightWeightPOS.Web --startup-project src\LightWeightPOS.Web --output-dir Infrastructure\Data\Migrations
```

### Seeding details (`DbInitializer`)

Runs only when `Database:SeedOnStartup=true` and `Seed:Enabled=true`. It is idempotent: roles and users are created if missing, settings are created once, and the catalog/sample sales exist only when there are no products yet.

- **3 roles** and **3 users**: Administrator (`admin@lightweightpos.local`), Manager (`manager@lightweightpos.local`), Cashier (`cashier@lightweightpos.local`) with the display names above and the passwords you set in secrets.
- **Branches**: `Main Branch` (head store) and sample `Tuol Kork Branch`; seeded products and sample sales are linked to `Main Branch`, with an optional branch assignment available on product create/edit and other branches can be created via `/Branches`. Re-running seed keeps existing branches and only adds missing ones.
- **Default store settings**: "Borey Mart", Phnom Penh address and phone, receipt footer, prefix `BM`, receipt number format `{PREFIX}-{DATE}-{SEQ:000000}`, no logo (sidebar uses initials/fallback icon), 10% tax, 4,100 KHR/USD, 30% max manual discount, KHQR enabled with merchant `Borey Mart` / city `Phnom Penh` / MCC `5999` / Bakong account `boreymart@acleda` and example mobile/labels, and the default security policy (min length 10, all character classes, 5 attempts / 5-minute lockout).
- **Catalog**: 6 categories (Beverages, Snacks, Groceries, Household, Personal Care, Fresh) and 33 products (including 7 coffee items) with unique SKUs/barcodes (EAN-style `8850001000xxx`), round whole-riel KHR prices/costs (e.g. water 3,000 KHR, rice 26,500 KHR, eggs 10,000 KHR), taxability (fresh items are non-taxable), final on-hand stock and reorder thresholds; every seeded product has an image at `wwwroot/images/products/seed-<sku>.png`, and seeded products belong to `Main Branch`. The final stock includes **3 low-stock items** (Sting Energy Drink 7 ≤ 10, Roasted Cashews 5 ≤ 6, Shampoo 6 ≤ 6) and **2 out-of-stock items** (Canned Sardines 0, Bath Soap 0).
- **Sample sales history** (when `Seed:IncludeSampleSales=true`): deterministic (`Random(20261225)`), 4–9 sales per day plus 2 on weekends for each of the **previous 35 days, never today**, with 1–4 lines, 1–3 units per line, ~14% chance of a 5% manager discount, KHR-primary payment mix — about 38% cash KHR, 12% cash USD, 36% KHQR (70% KHR / 30% USD) and 14% card USD — and receipt numbers `BM-yyyyMMdd-000001…` dated in the past. Sale and payment rows store KHR base amounts plus USD equivalents at the captured rate. Opening stock is computed as final stock + quantity sold, and a chained `StockAdjustment` is written for opening stock and every sale line, so the seeded on-hand quantities end exactly at the catalogue values (verified by the code and the smoke tests). Today's receipt sequence is untouched, so the first real sale today gets `…-000001`.
- Everything is written in a few `SaveChanges` batches; if sample generation would drive stock negative the seed throws rather than persisting inconsistent data.

**Resetting the dev database** (drops all data, then re-migrates/re-seeds on next run):

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"; $env:Database__MigrateOnStartup = "false"; $env:Database__SeedOnStartup = "false"
dotnet ef database drop --force --project src\LightWeightPOS.Web --startup-project src\LightWeightPOS.Web
dotnet ef database update --project src\LightWeightPOS.Web --startup-project src\LightWeightPOS.Web
```

Then start the app with the Development profile (or set `Database__SeedOnStartup=true`) to seed the fresh database.

---

## Build, test and run

```powershell
# 0) If needed, put the .NET 11 SDK on PATH (user-local install)
$env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"

# 1) Restore packages and the local EF tool
dotnet tool restore
dotnet restore LightWeightPOS.sln

# 2) Build (expect 0 warnings, 0 errors)
dotnet build LightWeightPOS.sln

# 3) Run the automated tests (expect 119 passed)
dotnet test LightWeightPOS.sln --no-build

# 4) One-time dev secrets for seeding (see Configuration)
dotnet user-secrets set "Seed:AdminPassword"   "<strong-password>" --project src\LightWeightPOS.Web
dotnet user-secrets set "Seed:ManagerPassword" "<strong-password>" --project src\LightWeightPOS.Web
dotnet user-secrets set "Seed:CashierPassword" "<strong-password>" --project src\LightWeightPOS.Web

# 5) Run with the Development profile (SQL Server Express + migrate + seed on startup)
dotnet run --project src\LightWeightPOS.Web --launch-profile https
# → https://localhost:7088  (http://localhost:5088 redirects to https)
```

If you only want to browse without a database, start the built host with startup migrate/seed disabled and a dummy connection string (pages/API that need the database will fail, but login/static assets render): set `Database__MigrateOnStartup=false`, `Database__SeedOnStartup=false`, `ASPNETCORE_ENVIRONMENT=Development`.

**Sign in** with the seeded emails (`admin@lightweightpos.local`, `manager@lightweightpos.local`, `cashier@lightweightpos.local`) and the passwords you set. If you change a seed email in configuration, use that email.

---

## NuGet packages and why they are used

### Web project (`src/LightWeightPOS.Web/LightWeightPOS.Web.csproj`)

| Package | Version | Why |
|---|---|---|
| `Microsoft.AspNetCore.Identity.EntityFrameworkCore` | 11.0.1 | ASP.NET Core Identity stores (users, roles, claims, tokens) persisted through EF Core; gives password hashing (PBKDF2 via `PasswordHasher`), lockout, security stamps and role management without custom auth code. |
| `Microsoft.EntityFrameworkCore.SqlServer` | 11.0.1 | SQL Server provider for EF Core: migrations, transactions, `rowversion` concurrency tokens, sequences and decimal mappings. |
| `Microsoft.EntityFrameworkCore.Design` | 11.0.1 | Design-time only (`PrivateAssets=all`): required by `dotnet ef migrations` / `database update`; not shipped to runtime consumers. |
| `QRCoder` | 1.10.0 | Renders the locally built KHQR payload into a PNG QR code in-process (pure .NET, no network, no native dependencies), satisfying the "no external APIs/assets" requirement. Used only by `QRCoderRenderer`. |

Everything else (MVC, Razor, Identity core, antiforgery, configuration, logging, localization) is part of the shared `Microsoft.AspNetCore.App` framework reference from `Microsoft.NET.Sdk.Web` — no extra packages needed.

### Test project (`tests/LightWeightPOS.Tests/LightWeightPOS.Tests.csproj`)

| Package | Version | Why |
|---|---|---|
| `Microsoft.NET.Test.Sdk` | 18.13.0 | Test host and `dotnet test` integration (VSTest). |
| `xunit` | 2.9.3 | Unit/integration test framework (`[Fact]`, `[Theory]`, assertions). |
| `xunit.runner.visualstudio` | 3.1.5 | VSTest adapter so `dotnet test` and Visual Studio discover xUnit tests (`PrivateAssets=all`). |
| `Microsoft.EntityFrameworkCore.InMemory` | 11.0.1 | Fast isolated database for service tests and the in-memory substitution inside the `WebApplicationFactory` smoke tests. |
| `Microsoft.AspNetCore.Mvc.Testing` | 11.0.1 | `WebApplicationFactory<Program>` to boot the real app pipeline in-process (routing, Identity cookies, antiforgery, views, middleware) for end-to-end smoke tests without a SQL Server. |

No JS build toolchain, no CSS framework, no client-side packages — the front end is plain HTML/CSS/JS served from `wwwroot`.

---

## Security notes

- **Authentication**: ASP.NET Core Identity with cookie auth (`BoreyMart.Auth`, HttpOnly, SameSite=Lax, 8-hour sliding expiration). Login/logout are custom MVC actions (`AccountController`); no public registration endpoints exist. `Logout` requires authentication.
- **Passwords**: policy is configuration-driven via `StoreSettings`/`SecurityPolicyStore`/`DynamicIdentityOptions` (default min length 10, upper + lower + digit + non-alphanumeric, required unique chars 1); hashed by Identity's `PasswordHasher` (no custom crypto, no passwords in config). Seed passwords come from user-secrets/environment only.
- **Lockout**: configurable via `StoreSettings` (default 5 failed attempts → 5-minute lockout per user), applied on password sign-in. Inactive users cannot sign in (and deactivation/role change refreshes the security stamp). Login requires a single-use local SVG CAPTCHA (`ICaptchaService`); phone or email identifiers are accepted.
- **Authorization**: role checks on every controller/action as per the permissions matrix (`Roles.Management = Administrator,Manager`), with server-side confirmation of discount permission on checkout. Sales history filters cashiers to their own `CashierId`.
- **Antiforgery**: `AutoValidateAntiforgeryToken` added globally as an MVC filter; forms include the token; `checkout.js`/`app.js` send it as the `RequestVerificationToken` header for JSON POSTs. Cookie is HttpOnly + SameSite=Strict. API posts without a valid header token are rejected with `400`.
- **Security headers** on every response (including errors and static files): `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: same-origin`, `Permissions-Policy` (camera/microphone/geolocation/payment/usb disabled), `Cross-Origin-Opener-Policy: same-origin`, and CSP `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'`. No inline scripts; the only inline style allowance is for dynamic widths/colors in Razor views.
- **HTTPS**: `UseHttpsRedirection` always; `UseHsts()` and the generic error page outside Development; developer exception page only in Development. Status-code pages re-execute to `/Home/StatusCode/{0}` for browsers (unknown URLs get a friendly 404 page) while API clients receive JSON.
- **Error handling**: unexpected API exceptions become problem details without stack traces in production; validation errors are field-keyed; no sensitive data is placed in problem details.
- **Concurrency & data integrity**: serializable checkout transaction, `rowversion` on `Product`, unique indexes on receipt number and checkout token, FK restrictions on history tables, explicit decimal precision, and server-side recomputation of all money.
- **Secrets**: connection strings and seed passwords are supplied outside source control (user-secrets/environment); `.gitignore` excludes `appsettings.Local.json`, `.env`, certificates and log/DB files. Production keeps startup seeding/migration off by default.
- **XSS**: Razor HTML-encodes output by default; JS builds DOM elements with `textContent`/attributes rather than injecting HTML from server strings (see `checkout.js`), and the CSP blocks inline scripts. Card/QR/bill inputs are length-limited and pattern-validated.
- **KHQR safety**: the QR payload is generated locally and the amount is rebuilt from the database on completion; the UI clearly states the QR is a payment request valid for five minutes and that the cashier must confirm the customer's payment in their banking app before completing the sale.

---

## Test suite

`tests/LightWeightPOS.Tests` contains **119 tests** (all passing):

| File | Coverage |
|---|---|
| `PricingEngineTests.cs` | KHR-base pricing: taxable/non-taxable mix, discount before tax, away-from-zero rounding (including half-riel), full discount, unit-price rounding before line extension, empty cart, USD equivalents; `Money` KHR/USD conversions and rounding helpers. |
| `KhqrPayloadBuilderTests.cs` | CRC-16/CCITT-FALSE check value (`"123456789"` → `0x29B1`) and self-consistency, root TLV structure (tags 00/01/29/52/53/54/58/59/60/62/99/63), nested Bakong account, additional data and timestamps, CRC coverage, USD vs KHR formatting, optional field omission, ASCII sanitisation/clipping, invalid input guards. |
| `TimeZoneHelperTests.cs` | Local↔UTC conversion, inclusive local date range → half-open UTC bounds, fallback to UTC for unknown/blank IDs, `Asia/Phnom_Penh` resolution on this runtime, offset formatting. |
| `StoreSettingsServiceTests.cs` | Validation of every field, boundary values, normalisation (prefix, Bakong account, trimming), default settings creation, invalid updates not persisting, disabling KHQR. |
| `CheckoutServiceTests.cs` | Server-side KHR repricing and USD equivalents, default payment currency KHR, discounts by role/cap, stock/validation errors, quotes never mutating data, branch restriction/shared products for quote and completion (sale records branch; another branch's product rejected), KHQR preview (USD/KHR, bill numbers, expiry, invalid currency/bill, disabled configuration), cash KHR/USD change and rounding, invalid tenders leaving no rows, idempotent retry (same sale, single receipt number and stock movement), token conflict across cashiers, completion stock failure, manual card reference rules, configured gateway approval/decline, card USD-only, KHQR completion with and without bill number, disabled KHQR, unknown payment method. |
| `ReportServiceTests.cs` | Dashboard today/month KPIs in KHR with USD equivalents, 14-day and 12-month series, top items ordering, payment mix incl. cash currency split, stock alert counts, branch-filtered dashboard/range sales and branch-aware stock alerts, range totals and every daily row including zero days, empty periods, invalid bounds, 366-day span, store-time-zone grouping across day boundaries (UTC vs `Asia/Phnom_Penh`). |
| `ReceiptNumberFormatterTests.cs` | Receipt template tokens/formatting, defaults and fallback, validation; security-policy validation ranges. |
| `StoreLogoServiceTests.cs` | Logo upload stores `images/brand/store-logo-{guid}.ext` and updates `StoreSettings.LogoPath`, replacement deletes the old file, remove deletes and clears path, repeated remove is a no-op, and unsupported type/extension, empty/missing/oversized (>2 MB) files are rejected without side effects. |
| `WebAppSmokeTests.cs` | Boots the real `Program` pipeline with `WebApplicationFactory`, substituting only the EF provider (InMemory), transaction coordinator (no-op) and receipt number generator (fake). Runs the real startup `DbInitializer` and asserts: anonymous page redirects and API 401 `application/problem+json`, security headers, login page and 404 page rendering, seeded 6 categories / 33 products / 3 users / settings / 100+ sample sales with KHR-consistent totals and stock, cashier sign-in, POS page configuration attributes (KHR cash default), catalog API, KHR quote math, cashier discount rejection, KHR cash completion with change, idempotent retry with a single stock deduction, sales history/details, management-page denials, logout invalidation, antiforgery requirement on JSON POSTs, 422 problem details with field keys, manager reports/inventory access vs users denial, admin settings/users access, and lockout after five failed passwords. |

`TestFakes.cs` provides the fixed clock (`FixedTimeProvider`), `FixedReceiptNumberGenerator`, `NoOpTransactionCoordinator`, `FakeQrCodeRenderer` and `FakeCardPaymentGateway`; tests use xUnit's `Assert` exclusively and do not touch a real database or network.

---

## Manual verification checklist

Run through this after starting the app against SQL Server (Development profile with migrate + seed on).

### A. Startup, database and seed

- [ ] `dotnet build LightWeightPOS.sln` → 0 warnings, 0 errors.
- [ ] `dotnet test LightWeightPOS.sln --no-build` → 119 passed.
- [ ] First `dotnet run` with Development profile and seed secrets completes without errors; logs mention migrations applied and seeded categories/products/sales/users.
- [ ] In SSMS/`sqlcmd`: `BoreyMartPos` database exists with `dbo.ReceiptNumberSequence`, `AspNetUsers`, `Products` (33 rows), `Categories` (6), `Branches` (2 seeded), `AuditLogs`, `Sales` (seeded history, none dated today local), `StockAdjustments`, `Payments`, `StoreSettings`.
- [ ] `SELECT NEXT VALUE FOR dbo.ReceiptNumberSequence` returns 1 before the first live sale (seeded sales did not consume the sequence).
- [ ] Restarting the app does not duplicate roles/users/products/sales (seed is idempotent).

### B. Authentication and roles

- [ ] `GET /` while signed out redirects to `/Account/Login`; `GET /api/catalog` returns `401` with `application/problem+json`.
- [ ] Sign in as cashier → lands on `/Checkout`; as manager/admin → lands on `/Reports`.
- [ ] Wrong password 5 times locks the account for 5 minutes; even the correct password is refused with the lockout message until it expires.
- [ ] Sign out (POST) returns to login and the session cookie no longer works. `GET /Account/Login` after sign-in redirects to the home page.
- [ ] Cashier: nav shows Checkout, Products (read-only), Inventory (browsable), Sales (own only); visiting `/Reports`, `/Settings`, `/Users`, `/Inventory/Adjust/{id}` shows Access Denied.
- [ ] Manager: can open Reports, Inventory, Products edit/create, Categories, Sales (all); `/Settings` and `/Users` are denied.
- [ ] Administrator: can open everything including Settings and Users.
- [ ] Response headers on any page include CSP, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy`, `Permissions-Policy`, COOP.

### C. Products, categories and inventory

- [ ] `/Products` lists active products with search and low/out-of-stock indicators; cashier sees no cost column/edit actions.
- [ ] Create a product (name, SKU, barcode, category, KHR price, KHR cost, tax flag, opening stock, reorder threshold; the form shows the USD equivalent at the current rate) → appears in the list and on the POS catalogue; duplicate SKU/barcode and invalid values (including non-whole-riel prices) are rejected with field errors.
- [ ] Edit a product's price/name → POS quote reflects the new price on the next cart change; historical sale details still show the old snapshot.
- [ ] Deactivate a product → it disappears from the POS catalogue and cannot be sold (API returns `422`), but remains visible in history/filters as designed.
- [ ] `/Inventory` lists all products with stock, threshold, status; `Low stock only` filter shows the 3 low + 2 out-of-stock seed items; search and Branch filter/column work.
- [ ] Adjust stock (add a positive and a negative adjustment with a reason/note) → stock updates, the adjustment appears in history/recent movements with user and timestamp, and negative stock is prevented or flagged per UI validation.
- [ ] Deactivate/reactivate a category on `/Categories`; validation prevents duplicate or blank names.
- [ ] `/Products` branch filter shows only products assigned to the selected branch plus shared products; product create/edit can assign a branch (or leave shared) and details show the branch.

### D. Checkout — catalog, cart and pricing

- [ ] On `/Checkout`, type in search (name/SKU/barcode) → results filter with debounce; pressing Enter with an exact barcode/SKU or scanning adds the item to the cart once.
- [ ] Add several items, change quantities with +/− and the numeric input, remove a line; totals update after each change and match hand calculation in KHR (primary, whole riel): taxable lines taxed at 10%, non-taxable seed items (Farm Eggs, Ripe Bananas) untaxed, with USD equivalents shown alongside at 4,100 KHR/USD.
- [ ] Adding a quantity beyond stock is blocked/limited (stock cap message) and the server also rejects over-stock quotes (`422`).
- [ ] As a manager, apply a discount (e.g. 10%) → discount is computed on subtotal, tax on the discounted taxable base, totals update; values over `MaxManualDiscountPercent` (30%) are rejected; as a cashier the discount field is unavailable and a forced API call is rejected.
- [ ] Editing the cart after a quote invalidates stale totals (the Complete button is disabled until the fresh quote arrives — "Waiting for the cart total").
- [ ] Clear cart returns the empty state with no stale totals.

### E. Checkout — payments and completion

- [ ] **Cash KHR** (default): 2 × water (3,000 KHR each, taxable) → subtotal 6,000, tax 600, total 6,600 KHR (~$1.61); tender 10,000 KHR → change 3,400 KHR (~$0.83); complete → success dialog with receipt number, totals and change; receipt is printable. Tender below total is rejected.
- [ ] **Cash USD**: switch to USD; total is shown in USD (~$1.61 for 2 × water); tender 5.00 → change 3.39 shown with a KHR approximate note; completing records the USD tendered/change plus KHR equivalents.
- [ ] **KHQR**: KHR is the default currency; generate a KHR QR (and again with USD) → Generate shows a QR dialog with locally rendered image, amount, bill number and countdown; verify the payload text starts with `000201010212` and contains `5303116` (KHR) / `5303840` (USD), `5802KH`, the bill number and a valid CRC (tag `6304`). Wait >5 minutes → QR expires and must be regenerated; changing cart/discount/currency invalidates the old QR. Confirm payment → complete → receipt/payment details show KHQR method, bill number and payload. Disabling KHQR in Settings removes the option.
- [ ] **Card**: default manual mode asks for the terminal reference (2–64 chars); missing/short/too-long reference is rejected; completing stores the reference and prints it on the receipt; changing Settings/method after entering data resets appropriately.
- [ ] After a completed sale: stock decreases exactly once, a `StockAdjustment` row "Sale {receipt}" exists, a `Payment` row exists, and the sale appears in Sales (cashier sees own, manager sees all).
- [ ] Simulate a retry: submit the same `checkoutToken` again (browser back/retry or repeated API call) → the same sale/receipt number is returned, with no extra stock movement or receipt number consumed.
- [ ] Simulate a competing sale of more than on-hand stock in two sessions → one succeeds and the other fails with a stock/concurrency message; nothing is partially persisted; stock never goes negative.
- [ ] **Print receipt**: the success dialog and `/Sales/Details/{id}` print layout hide navigation/buttons and show store header, receipt number, date/time (store time zone), cashier, line items with quantity × KHR unit price and KHR line totals, subtotal, discount, tax, total KHR with USD equivalent, payment details, change and footer.
- [ ] "New sale" resets the cart, payment choice and token for the next customer.

### F. Sales history

- [ ] `/Sales` lists newest first with pagination; search by receipt number or cashier; filter by date range, payment method and branch; Branch column shows the sale branch; cashier results exclude other cashiers' sales even when manipulating query parameters (server-side filter).
- [ ] `/Sales/Details/{id}` shows items, KHR totals with USD equivalents, branch, payment information, uploaded receipt logo/initials and print button; cashier cannot open another cashier's sale (denied/not found).
- [ ] `/Sales/Details/{nonexistent}` returns the friendly 404 page.

### G. Reports

- [ ] `/Reports` dashboard: today's total/transactions, month totals, 14-day chart/table and 12-month chart (KHR primary with USD equivalents) include the new sale; top 10 items by quantity/gross; payment mix counts and KHR/USD cash split; low/out-of-stock counts match Inventory.
- [ ] `/Reports/Range?from=…&to=…`: validate default range, a single day, a custom range; totals equal sum of daily rows; gross − discounts = net; net + tax = collected; average = collected / transactions; top items and payment mix respect the range; invalid ranges (start after end, >366 days, garbage) show validation errors or defaults as designed.
- [ ] Sales made near local midnight are grouped by the store time zone (`Asia/Phnom_Penh`), not UTC. (Automated tests cover UTC vs +7 boundary.)
- [ ] Cashier cannot open `/Reports` or `/Reports/Range`.

### H. Settings and users

- [ ] `/Settings` loads current values; invalid values (blank store name, tax > 100, exchange rate ≤ 0, missing Bakong account while KHQR enabled, bad MCC) are rejected with messages and nothing is saved.
- [ ] Upload a store logo on `/Settings` (PNG/JPG/WebP/GIF ≤ 2 MB) → preview, sidebar brand mark and new sale receipts show the logo; invalid type/oversized upload is rejected; Remove logo deletes the file and falls back to the icon/initials. Upload/remove is logged in `/Audit`.
- [ ] `/Branches` (administrator only): create/edit/toggle a branch; duplicate name rejected; non-admins get Access Denied.
- [ ] `/Reports` and `/Reports/Range` accept a branch filter; dashboard subtitle shows the selected branch, and KPIs/logs/stock alerts are scoped to that branch; "All branches" restores all-branch totals.
- [ ] `/Checkout` branch picker limits the catalog to the selected branch + shared products; changing branch reloads the catalog and clears stale quote/token/QR cart state; completing a sale stores the branch and receipt detail shows it; trying to sell another branch's product via API returns `422`.
- [ ] Sidebar **Hide menu / Show menu** toggle hides and restores the desktop sidebar, remembers the choice in `localStorage` (`lwpos.nav.hidden`) across reloads/navigation, and is not shown at ≤1080px (where the off-canvas hamburger remains the single menu control).
- [ ] Valid change of tax rate/exchange rate/discount cap/receipt prefix takes effect on the next quote and sale; receipt numbers use the normalised prefix; a new QR uses the new KHQR merchant details.
- [ ] Disabling KHQR and completing a cash sale works; POS no longer offers KHQR.
- [ ] `/Users` lists users with role and active state; create a new user (strong password enforcement shown), duplicate email rejected; edit name/role/active state; the last administrator cannot be deactivated/locked out (per controller safeguards); deactivating a user or changing role forces re-login within 2 minutes; deactivated users cannot sign in.
- [ ] `/Account/AccessDenied` and unknown URLs render friendly pages; `/Home/Error` renders for production-style failures.

### I. Responsive/accessibility sanity

- [ ] Desktop (≥1280 px), tablet (~768 px) and mobile (~390 px): sidebar collapses to an accessible toggle, checkout catalog/cart stack, payment/QR dialogs fit and trap focus, ESC closes dialogs, labels/`aria-*` attributes present, keyboard-only operation of search → add → payment → complete works.
- [ ] No network requests go to external hosts (DevTools Network tab); fonts are system fonts; icons come from the inline SVG sprite; favicon and CSS/JS are local.

---

## Integration assumptions and future work

- **KHQR / Bakong**: The app generates EMVCo-style dynamic KHQR payloads with CRC-16/CCITT-FALSE and Bakong account tag `29`. It assumes the merchant's Bakong account ID (e.g. `name@bank`), merchant name/city, MCC, optional mobile/store/terminal labels are configured in Settings. **Payment confirmation is manual**; there is no Bakong Open API call, no webhook and no automatic transaction verification. Verifying payment status would require a Bakong/partner API client and credentials, plus a background check keyed by bill number. Amount formatting follows common KHQR conventions (USD two decimals, KHR whole riel); validate against your acquirer's exact spec before going live, and treat the QR preview as a request only.
- **Card payments**: The default is `ManualCardTerminalGateway` (`IsConfigured = false`) — cashiers key the approval code from a standalone terminal, and the code is stored as a reference. To integrate a real terminal/acquirer, implement `ICardPaymentGateway.AuthorizeAsync`, register it in `Program.cs` (replacing the manual registration), and map declines to `CardAuthorizationResult(false, …, message)`. No card numbers are collected or stored. Card payments are USD-only in this build.
- **Receipt printing**: Printing uses the browser's print dialog via `window.print()` and print-specific CSS (58/80 mm-friendly). A dedicated ESC/POS or network printer integration is out of scope.
- **Barcode scanner**: scanners are assumed to act as keyboard wedges (fast keystrokes + Enter) into the product search box, which adds an exact barcode/SKU match to the cart.
- **Tax**: one global rate applied to taxable products; prices are tax-exclusive. Multiple tax classes, tax-inclusive pricing or per-line overrides are not implemented.
- **Discounts**: order-level percentage only (no per-line discounts, coupons, loyalty or fixed-amount discounts). Manual discounts are capped by `MaxManualDiscountPercent` for Manager/Administrator; cashiers cannot discount.
- **Inventory**: stock is single-location on-hand quantity; products can be assigned to a branch (or shared), and reports/inventory views can filter by branch, but there is no per-branch stock quantity yet. No purchase orders, suppliers, goods-receiving workflow, stocktakes or returns/refunds; corrections are audited manual adjustments. Sales are never edited; the schema supports a `SaleStatus.Voided` value but no void/refund UI is included.
- **Branches**: reference data linked to products and sales for filtering/checkout scoping. Users/cashiers are not yet assigned to branches, and settings/prices remain company-wide; stock is not tracked per branch.
- **Exchange rate**: a single admin-configured KHR-per-USD rate (4 decimal places); all prices and totals are KHR and USD amounts are derived equivalents computed at quote/completion time. The rate used is stored on each sale/payment. Card payments remain USD-only and are authorized for the derived USD total.
- **Time zone**: business dates, reports, receipt date stamps and dashboard "today" use `Store:TimeZoneId` (default `Asia/Phnom_Penh`). The host must be able to resolve that ID (IANA IDs work on Windows with ICU, which .NET 11 ships).
- **Users**: administrators create accounts and set initial passwords (no email invites, password reset emails or self-service reset; no two-factor authentication enabled by default). Lockout and security stamps are enabled.
- **Deployment**: assumes a single web instance or a shared SQL Server; `rowversion` + serializable transactions protect stock across instances. Antiforgery cookies are `SameSite=Strict` and auth cookies `SameSite=Lax`; if hosting behind a reverse proxy on a different site, configure forwarded headers/data protection key persistence and HTTPS termination accordingly. No background job scheduler is needed; startup migration/seeding are opt-in flags.
- **Reporting scale**: reports for a date range load the window's completed sales and items into memory and aggregate with LINQ. This is fast for a neighborhood mart's volumes; very large ranges (up to 366 days) on high-volume stores could be moved to SQL-side aggregation views later.
- **Localization / UI**: English UI, invariant numeric parsing (`.` decimal separator), system font stack, light theme with warm paper + forest green + papaya accent. Khmer localization of labels/receipts could be added later.
- **Voided sales**: excluded from all reports if created directly in data; there is no UI to void a completed sale.

---

## Verification notes for this workspace

Performed here (Windows, .NET SDK 11.0.101, Node available, SQL Server Express at `localhost\SQLEXPRESS`):

- `dotnet build LightWeightPOS.sln` → succeeded, **0 warnings, 0 errors**.
- `dotnet test LightWeightPOS.sln --no-build` → **119 passed, 0 failed** (unit tests + `WebApplicationFactory` integration smoke tests that run the real startup seeding, Identity login/logout, lockout, antiforgery, checkout quote/complete/retry, stock deduction, sales views, reports and role restrictions against an in-memory EF provider; includes branch scoping and store-logo tests).
- Dropped and recreated `BoreyMartPos` on SQL Server Express; `dotnet ef database update` applied `InitialCreate` then `KhrBaseCurrency`. Verified in `INFORMATION_SCHEMA.COLUMNS` that product `UnitPrice`/`CostPrice` are `decimal(18,0)` and KHR/USD sale/payment columns exist with the expected precision (rates `decimal(18,4)`).
- Starting the built host in Development against `localhost\SQLEXPRESS` (`BoreyMartPos`) migrated and seeded 3 roles, 3 users, default settings, 6 categories, 33 products (including 7 coffee items, all with seed photos; water 3,000 KHR / cost 1,800 KHR, etc.), 232 sample sales and 614 stock movements; sale/payment rows store KHR base amounts plus USD equivalents (145 KHR vs 87 USD payments in the generated mix).
- Live HTTP smoke against that host (Node `fetch`, admin login with antiforgery): `/Checkout` returned `200` with KHR total markup and `data-cash-currency="Khr"`; `/api/catalog` returned water `unitPriceKhr=3000`, `unitPriceUsd=0.73`, stock 48; `/api/checkout/quote` for 2 × water returned `subtotalKhr=6000`, `taxTotalKhr=600`, `totalKhr=6600`, `totalUsd=1.61` at rate `4100`; `/api/checkout/complete` with KHR cash tender 10,000 returned `200` with receipt `BM-20261228-000001`, `changeAmount=3400`, `changeAmountKhr=3400`, `changeAmountUsd=0.83`; retrying the same token returned the same sale/receipt with no extra stock deduction (stock moved 48 → 46 once); `/Sales/Details/{id}` returned `200` containing the receipt number and KHR total.
- `node --check` passed for `wwwroot/js/app.js` and `wwwroot/js/checkout.js`.
- Anonymous checks: `/Account/Login` returned `200`, `/Checkout` redirected (`302`), `/api/catalog` returned `401`.
- Browser QA via Playwright against the live SQL Server-backed Development host (freshly dropped/re-seeded `BoreyMartPos`, 2 branches: Main Branch and Tuol Kork Branch): admin login with CAPTCHA; Settings logo upload, preview, sidebar display, remove and re-upload; Products branch filter/reassignment and details subtitle; Checkout branch picker (32 catalog cards at Main Branch, 1 at Tuol Kork) and completed a cash sale at Tuol Kork (sale `BranchId=2`); `/Sales/Details/231` shows the uploaded receipt logo (loaded) and `Tuol Kork Branch`; `/Sales?branchId=2` (1 row) vs branch 1 (12 rows); `/Inventory?branchId=2` (13 rows, only branch/shared products) vs branch 1 (24 rows); `/Reports?branchId=2` and `/Reports/Range?...&branchId=2` scoped KPIs/rows; desktop nav Hide/Show menu toggle, `localStorage` persistence across reload and restore; mobile (800px) smoke check showing one hamburger and working off-canvas sidebar. No console/page errors were observed in the exercised flows; screenshots were saved under `src/LightWeightPOS.Web/.playwright-mcp/`.
- Latest migration `20261231021824_AddBranchScopingAndStoreLogo` was applied after dropping/recreating the dev database; `sqlcmd` confirmed seeded branches/products/sales linkage and settings logo path.

Not performed here:

- Exhaustive manual checklist coverage of every dialog/print/keyboard flow and every responsive breakpoint (e.g. KHQR/card checkout overlays, printing, full 390px mobile walkthrough, non-admin branch/audit/settings denial flows) still needs a human or additional browser pass; use the [Manual verification checklist](#manual-verification-checklist). The Playwright pass above covered login, logo, branches, checkout, sales, inventory, reports, nav toggle and an 800px mobile smoke check.

Issues found and fixed during verification (for reference): Razor views were relocated from `Web/Views` to `Views` so compiled view identifiers match MVC's lookup; API 401/403 responses now write `application/problem+json`; the custom status-code page now binds the code from the `{id}` route value; `AccountController.Logout` now actually requires authentication (the class-level `[AllowAnonymous]` had overridden its `[Authorize]`); the checkout JS discards stale in-flight KHQR previews when the cart/currency changes; `PricingEngine` now rounds the unit price before extending line totals; and `SqlReceiptNumberGenerator` now executes `SELECT NEXT VALUE FOR dbo.[ReceiptNumberSequence]` directly on the current connection/transaction because EF's `SqlQueryRaw` wrapper (`SELECT TOP(2) ... FROM (SELECT NEXT VALUE FOR ...)`) is rejected by SQL Server (error 11719).
