# Light Weight POS - Design System

## Overview
Light Weight POS is a lightweight point-of-sale system for neighborhood marts in Phnom Penh, Cambodia. It handles checkout with dual KHR/USD pricing, KHQR payments, inventory management, sales reporting, and administrator controls.

**Product Type:** E-commerce / POS System  
**Target Audience:** Mart owners, cashiers, managers, administrators  
**Primary Context:** Daily retail operations, checkout counter, back-office management  
**Stack:** ASP.NET Core MVC, Razor Views, vanilla JavaScript, CSS (no frameworks, no CDN dependencies)

---

## 1. Visual Design Direction

### Color Palette
| Token | Value | Usage |
|-------|-------|-------|
| `color.background` | `#FAFAF0` (warm paper) | Main background |
| `color.surface` | `#FFFFFF` | Cards, modals, receipt cards |
| `color.primary` | `#2D5A27` (forest green) | Primary actions, links |
| `color.secondary` | `#6B8F67` (forest green lighter) | Secondary actions |
| `color.error` | `#B00020` (doc red) | Error states, validation |
| `color.on-background` | `#2D2D2D` (dark charcoal) | Text on background |
| `color.on-surface` | `#212121` | Body text, secondary text |
| `color.warning` | `#B58335` (papaya) | Warnings, low stock |
| `color.success` | `#4C1` (dark green) | Success states |

**Color Usage Rules:**
- Primary actions use `color.primary` with `color.on-background` contrast
- Error text must meet 4.5:1 contrast ratio (WCAG AA)
- Success states use `color.success` 
- Never use raw hex values in Razor components — rely on CSS custom properties

### Typography
| Token | Value | Usage |
|-------|-------|-------|
| `font.heading` | `system-ui, -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", Arial, "Noto Sans", sans-serif; font-weight: 700; line-height: 1.3` | Page titles, headings |
| `font.body` | `system-ui, -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", Arial, "Noto Sans", sans-serif; font-weight: 400; line-height: 1.5` | Body text, form labels |
| `font.label` | Same as body, font-weight: 500 | Form labels |
| `font.size.base` | `16px` (minimum on mobile — prevents iOS auto-zoom) |
| `font.size.sm` | `14px` | Secondary text, hints |
| `font.size.lg` | `18px` | Large text, page headers |

**Type Scale (incremental):** `12  14  16  18  24  32`  
Use font-weight hierarchy: Bold (600–700) for headings, Regular (400) for body, Medium (500) for labels.

### Spacing System
Use 4px/8px incremental spacing scale (Material Design):
- `space-1` = 4px
- `space-2` = 8px
- `space-3` = 12px
- `space-4` = 16px
- `space-5` = 20px
- `space-6` = 24px
- `space-8` = 32px
- `space-10` = 40px

### Icon System
- Use **SVG sprite icons** from `Views/Shared/_SvgSprite.cshtml`
- Icon set: custom sprite with store-relevant icons (cart, qr, lock, user, etc.)
- Never use emoji as icons
- Decorative icons get `aria-hidden="true"`; meaningful icons need `aria-label`
- Minimum touch target: 44×44px

### Style Qualifiers
- **Mobile-first** responsive design — content flows from small to large screens
- **No horizontal scroll** on mobile devices
- **Respect `prefers-reduced-motion`** — reduce/disable animations when requested
- **Dark mode not currently supported** — design for light mode only

---

## 2. Page-Specific Design Notes

### 2.1 Home / Dashboard
- Topbar shows current date, user role, and quick actions
- Sidebar navigation with predictable hierarchy
- Desktop (`min-width: 1081px`) has a **Hide menu / Show menu** toggle (`[data-nav-visibility]`) beside the topbar context; it toggles `body.nav-hidden` and persists in `localStorage` key `lwpos.nav.hidden` (restored before paint on reload). Hiding removes the sidebar and expands the content shell to one column. The toggle is hidden at ≤1080px because the off-canvas hamburger already owns mobile navigation.
- Sidebar brand mark renders the uploaded store logo (`StoreSettings.LogoPath` under `wwwroot/images/brand/`) inside a white rounded tile; when no logo is set it falls back to the SVG store icon. Keep the logo `object-fit: contain` so non-square uploads are not cropped.
- An optional **Branch** selector appears on Dashboard/Reports (and branch filter selects on Products, Inventory, Sales); selecting a branch scopes the figures and displays the branch name in the dashboard subtitle.
- Card-based layout for stats/dashboard panels
- No horizontal scroll at any breakpoint

### 2.2 Checkout
- Product grid uses `.product-grid` with responsive columns
- Product cards have `.product-card` with state classes (`is-out`, `is-low`, `is-in-cart`)
- The topbar branch picker (`#checkout-branch`) selects the selling branch; the catalog only shows products assigned to that branch or shared products (`BranchId = null`). Changing the branch reloads the catalog and invalidates quote/token/QR state.
- Cart summary area with tax row that can be hidden when tax = 0
- Payment methods: Cash, KHQR, Card
- "Complete sale" button disabled until quote is fresh
- KHQR preview valid for 5 minutes

### 2.3 Products/Catalog
- Product index with filterable, paged results (search, category, branch, status, low-stock)
- Branch column shows the assigned branch, or `All branches` when shared
- Product form with identity, pricing, inventory and branch assignment sections
- Details view showing price, stock, tax status, margin, photo and branch
- Images displayed on product cards and detail views

### 2.4 Settings
- Store details (name, address, phone, receipt footer)
- Store logo upload/remove (JPG/PNG/WebP/GIF, ≤2 MB, previewed in a square `.settings-logo-preview` tile; served from `wwwroot/images/brand/`)
- Pricing (tax rate, exchange rate, discount limits)
- KHQR configuration
- Receipt number format configuration
- Security/password policy settings
- Audit log viewer

### 2.5 Auth (Login/AccessDenied)
- Login form with email/password + CAPTCHA
- Branded as "Light Weight POS" (not "Neighborhood POS")
- Remember me checkbox
- Failed attempt lockout after configurable max attempts

### 2.6 Sales/Receipts
- Receipt header shows the uploaded store logo (`.receipt-logo`, 64×64, centered) when configured, otherwise the initials mark, followed by the store name and **branch name** (`.receipt-branch`)
- Receipt displays items, totals, payment method, reference
- Receipt footer from settings
- Tax line only shown when tax rate > 0
- Printable via browser print
- Sales list includes a Branch filter and Branch column; Details shows the sale branch (legacy sales without a branch show a dash)

---

## 3. Design Tokens (CSS Custom Properties)

These are declared in a global stylesheet and used throughout the app:

```css
:root {
  --color-background: #FAFAF0;
  --color-surface: #FFFFFF;
  --color-primary: #2D5A27;
  --color-secondary: #6B8F67;
  --color-error: #B00020;
  --color-on-background: #2D2D2D;
  --color-on-surface: #212121;
  --color-warning: #B58335;
  --color-success: #4C1;
  
  --font-family: system-ui, -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", Arial, "Noto Sans", sans-serif;
  --font-size-base: 16px;
  --font-size-sm: 14px;
  --font-size-lg: 18px;
  --font-weight-heading: 700;
  --font-weight-body: 400;
  --font-weight-label: 500;
  --line-height-base: 1.5;
  
  --space-1: 4px;
  --space-2: 8px;
  --space-3: 12px;
  --space-4: 16px;
  --space-5: 20px;
  --space-6: 24px;
  --space-8: 32px;
  --space-10: 40px;
}
```

---

## 4. Anti-Patterns to Avoid

| Anti-Pattern | Reason |
|--------------|--------|
| Raw hex values in Razor view components | Inconsistent theming, hard to maintain |
| Emoji as icons | Accessibility failure, unprofessional appearance |
| Hover-only interactions | Fails on touch devices |
| Placeholder-only labels | Accessibility failure, disappears on input |
| Horizontal scroll on mobile | Poor UX, breaks layout |
| Inconsistent spacing | Visual clutter, unprofessional |
| Ignoring `prefers-reduced-motion` | Accessibility violation |
| Fixed px widths that don't scale | Breaks on different screen sizes |
| Over 5 items in bottom navigation | Reduces discoverability (Material Design guideline) |
| No focus visible on interactive elements | Keyboard accessibility failure |
| Color-conveyed-only meaning | WCAG failure for colorblind users |

---

## 5. Implementation Priority

| Priority | Area | Notes |
|----------|------|-------|
| 1 | Accessibility (contrast, focus, labels, ARIA) | CRITICAL — legal requirement |
| 2 | Touch target sizes (44×44px min) | CRITICAL — cashiers use touch screens |
| 3 | Mobile-first responsive layout | HIGH — market stalls use tablets/phones |
| 4 | Style consistency (colors, typography, spacing) | HIGH — professional appearance |
| 5 | Forms & feedback (validation, error placement) | MEDIUM — cashier workflow efficiency |
| 6 | Animation & motion | MEDIUM — subtle, purposeful only |
| 7 | Navigation patterns | HIGH — predictable navigation is essential |

---

## 6. Recent Changes (this session)
- Branding: "Neighborhood POS" → "Light Weight POS" in `_Layout.cshtml` and `_AuthLayout.cshtml`
- Added design tokens and color palette to `DESIGN.md`
- Added configurable store logo (Settings upload/remove, sidebar brand mark, receipt header) and branch scoping (Products, Inventory, Sales, Reports, Checkout; sale records branch)
- Added desktop sidebar Hide/Show menu toggle persisted in `localStorage` (`lwpos.nav.hidden`), hidden on ≤1080px where the off-canvas menu already handles navigation
- Earlier expanded features: product image upload, receipt format configuration, CAPTCHA/phone login, audit trail, security settings, configurable password/lockout policy, multiple open carts
