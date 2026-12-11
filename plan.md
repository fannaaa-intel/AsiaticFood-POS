# Asiatic Food — POS Module Plan

> Locked plan. Build phase by phase. Do not skip ahead.
> Business: **Asiatic Food**, Centro 8, Aparri, Cagayan (single branch).

> **For every phase prompt — read first.** Phases 0–5 are built. This file was updated
> afterwards with the client's approved design decisions (section 3, section 7 and
> section 10). Those decisions are final: **do not re-adjust them** when a phase prompt
> describes the shell, login, colors, header, toast or window chrome differently. Build
> each new phase *inside* the existing look and reuse the existing controls
> (`UI\Theme\*`). Only change them if the client asks in that phase.

---

## 1. Context

- The full system has **4 modules**: **POS**, Inventory, Procurement, Accounting.
- **This project builds the POS module only.**
- For now POS has its **own database** (`pos_db`). It also owns `products` and `categories` until the modules are merged, so keep those tables simple and clearly named.
- Out of scope: inventory adjustments, suppliers, purchase orders, accounting ledgers, barcode scanning, card payments, multi-branch.

## 2. Tech stack

| Item | Choice |
|---|---|
| Language | VB.NET |
| UI | Windows Forms, **.NET Framework 4.8** (chosen in Phase 0; classic `.vbproj`, Option Strict On) |
| Database | MySQL / MariaDB via **XAMPP** (localhost:3306, user `root`, empty password by default) |
| DB driver | `MySql.Data` (MySQL Connector/NET) NuGet package |
| Printing | `System.Drawing.Printing.PrintDocument` + `PrintPreviewDialog` |
| Password hashing | SHA-256 + per-user salt (or BCrypt.Net-Next if NuGet allowed) |

Rules:
- Always use **parameterized queries** (`@param`). Never build SQL by string concatenation.
- Connection string lives in **one place** (`App.config` or a `Db` module).
- Money uses `Decimal` in VB and `DECIMAL(12,2)` in MySQL. Never `Double`.
- Wrap checkout and void in a **MySQL transaction**.

## 3. Design system (LOCKED)

### Colors
| Token | Hex | Use |
|---|---|---|
| Sidebar gradient | `#C9AE9F` → `#A8877A` → `#866255` → `#5F453B` (angled ~170°) | Sidebar background |
| Primary | `#866255` | Main buttons, active states, key figures |
| Primary hover | `#6E5045` | Button hover |
| Tint | `#F6F1EF` | Subtle highlights, selected rows |
| Canvas | `#FAF8F7` | Content background |
| Surface | `#FFFFFF` | Cards, panels, inputs |
| Border | `#E8E1DE` | 1px hairlines |
| Text | `#2B211E` | Primary text |
| Muted text | `#8A7A74` | Labels, captions |
| Accent | `#C4A385` | Sparing accent (replaces old gold `#FFC000`) |
| Success | `#5F7F5A` on `#EEF2EC` | OK / saved |
| Warning | `#8A5A2B` on `#F6EBDD` | Low stock |
| Danger | `#A8574A` on `#F6E4E0` | Out of stock, void, errors |
| **Jade** (balance color) | `#2E7D78`, soft `#E2F0EE`, light `#8FD3C9` (on brown) | Added by the client for balance: input focus, secondary-button hover, chips/dots, highlight icons, info toast, empty-state icons. **Brown stays the color of main actions.** |

All tokens live in `UI\Theme\Theme.vb` (`Theme.Primary`, `Theme.Jade`, …). Never hard-code hex values in screens.

### Sidebar (approved as built — keep as is)
- Gradient drawn in the sidebar panel's `Paint` event with `LinearGradientBrush` + `ColorBlend` (4 stops above).
- Menu text white; **active item = white rounded pill with `#866255` text**.
- Logo block at top (white "A" tile + "Asiatic Food" / "POS system"), **Log out** pinned at bottom.
- Flush, full height, 240px wide. The client said to keep this sidebar exactly as it is.

### Window chrome, header and toast (approved as built)
- **No Windows title bar** on any window: borderless forms that open **maximized** (to the working area, taskbar stays visible), with a soft shadow and 1px frame when restored. Drag by the header / logo area, double-click to maximize, edges resize.
- Window buttons sit together in a **white capsule** (`WindowCapsule`) and fade in on hover; close turns red.
- Main header has **no bar**: it sits on the canvas — small date line above the page title (left), **user chip** (jade dot, name, role) and the window capsule (right).
- **Toast** = pill **centered at the top** of the content area, slides down, countdown ring around its icon (`MainForm.ShowToast`).
- Motion: button hovers fade; keep animations short and subtle.
- Must not look like the client's other systems (no white header bar, no initials avatar, no centered empty-state card).

### Typography & shape
- One font: **Segoe UI** (Regular / Semibold). No Agency FB, Times New Roman, Century.
- Sizes: page title 16–18pt, body 10pt, captions 9pt, big totals 20–24pt.
- Cards: white, 1px `#E8E1DE` border, rounded corners (~12px via custom paint/region).
- Buttons: flat, rounded, min height 40px. Primary = filled `#866255`, white text. Secondary = white with border.

### UI/UX rules (entry-level, minimalist, modern)
1. Few screens. Cashier sees only **Point of sale** and **Sales**.
2. **One primary action per screen** (e.g. big **Pay** button on POS).
3. Large click targets (≥ 40px). Product tiles big and easy to hit.
4. Plain words: "Pay", "Hold", "Void", "Change". No codes or jargon shown.
5. Minimize typing: tiles, +/− buttons, quick cash buttons (₱100, ₱500, ₱1000, Exact).
6. Feedback: small toast for success ("Sale saved"), red inline text for errors. Avoid MessageBox for normal flow.
7. Destructive actions need confirmation + admin password.
8. Friendly empty states (icon + one line, e.g. "No sales yet today"). Never a blank grid. Custom dialogs only — never the plain Windows MessageBox.
9. Same page header, card style, and button placement on every screen.
10. Optional shortcuts: F2 search, F12 pay, Esc cancel.

## 4. Roles

| Feature | Admin | Cashier |
|---|---|---|
| Dashboard | ✅ | ❌ |
| Point of sale | ✅ | ✅ |
| Sales history | ✅ all | ✅ own sales only |
| Request void | ✅ | ✅ |
| Approve void | ✅ | ❌ |
| Products & categories | ✅ | ❌ |
| Reports / Z reading | ✅ | ❌ |
| Users | ✅ | ❌ |
| Settings | ✅ | ❌ |

Sidebar (admin): Dashboard, Point of sale, Sales, Products, Reports, Users, Settings.
Sidebar (cashier): Point of sale, Sales.

## 5. Database — `pos_db`

```sql
users(
  user_id INT PK AI, full_name VARCHAR(100), username VARCHAR(50) UNIQUE,
  password_hash VARCHAR(255), password_salt VARCHAR(64),
  role ENUM('admin','cashier'), is_active TINYINT(1) DEFAULT 1,
  created_at DATETIME DEFAULT CURRENT_TIMESTAMP)

categories(
  category_id INT PK AI, name VARCHAR(60) UNIQUE, is_active TINYINT(1) DEFAULT 1)

products(
  product_id INT PK AI, category_id INT FK, name VARCHAR(120), unit VARCHAR(40),
  price DECIMAL(12,2), stock_qty INT DEFAULT 0, low_stock_level INT DEFAULT 10,
  is_vatable TINYINT(1) DEFAULT 1, image_path VARCHAR(255) NULL,
  is_active TINYINT(1) DEFAULT 1)

sales(
  sale_id INT PK AI, receipt_no VARCHAR(20) UNIQUE, user_id INT FK,
  sale_date DATETIME, subtotal DECIMAL(12,2),
  discount_type ENUM('none','senior','pwd','manual') DEFAULT 'none',
  discount_amount DECIMAL(12,2) DEFAULT 0,
  vatable_sales DECIMAL(12,2), vat_amount DECIMAL(12,2), vat_exempt_sales DECIMAL(12,2),
  total DECIMAL(12,2),
  status ENUM('completed','held','voided') DEFAULT 'completed',
  day_close_id INT NULL FK)

sale_items(
  sale_item_id INT PK AI, sale_id INT FK, product_id INT FK,
  product_name VARCHAR(120), price DECIMAL(12,2), qty INT, line_total DECIMAL(12,2))
  -- name & price are SNAPSHOTS so old receipts stay correct

discount_details(
  sale_id INT PK FK, id_number VARCHAR(50), customer_name VARCHAR(100))

payments(
  payment_id INT PK AI, sale_id INT FK, method ENUM('cash','gcash'),
  amount_tendered DECIMAL(12,2), change_amount DECIMAL(12,2), reference_no VARCHAR(50) NULL)

voids(
  void_id INT PK AI, sale_id INT FK UNIQUE, reason VARCHAR(60), notes VARCHAR(255) NULL,
  requested_by INT FK, approved_by INT FK, voided_at DATETIME)

day_closes(
  day_close_id INT PK AI, business_date DATE UNIQUE, closed_by INT FK, closed_at DATETIME,
  gross_sales DECIMAL(12,2), total_discounts DECIMAL(12,2), total_vat DECIMAL(12,2),
  void_count INT, void_total DECIMAL(12,2), net_sales DECIMAL(12,2),
  cash_total DECIMAL(12,2), gcash_total DECIMAL(12,2), transaction_count INT,
  first_receipt VARCHAR(20), last_receipt VARCHAR(20))

settings(
  setting_key VARCHAR(50) PK, setting_value VARCHAR(255))
  -- business_name, address, tin, email, vat_rate (12), receipt_footer,
  -- paper_width (58|80), receipt_prefix (OR-), next_receipt_no
```

Seed data: 1 admin (`admin` / `admin123`, must change), 1 cashier, settings defaults, 3–4 categories (Pancit, Sauces, Snacks, Drinks), ~12 sample products (Canton Noodles 227g, Bihon Rice Noodles 227g, etc.).

## 6. Business rules

### Pricing & VAT (Philippines)
- Prices are **VAT-inclusive**. VAT rate from settings (default 12%).
- `vatable_sales = vatable_total / 1.12`, `vat_amount = vatable_total - vatable_sales`.
- Non-vatable products go to `vat_exempt_sales`.

### Senior citizen / PWD discount
- Entry-level rule: applies to the whole sale.
- Remove VAT first (sale becomes VAT-exempt), then **20% off** the VAT-exclusive amount.
- Requires **ID number** and **name** → saved in `discount_details` and printed on receipt.
- Manual discount (₱ or %) = **admin only** (admin password prompt when cashier uses it).

### Payment
- **Cash**: amount tendered ≥ total; show change. Quick buttons ₱100 / ₱500 / ₱1000 / Exact.
- **GCash**: reference number required (validated non-empty).
- No card payments.

### Receipt number
- Format `OR-000001`, sequential, never reused, never deleted (voided receipts keep their number).

### Checkout (one DB transaction)
1. Validate stock for every line.
2. Insert `sales`, `sale_items`, `payments`, `discount_details` (if any).
3. Deduct `products.stock_qty`.
4. Increment `next_receipt_no`.
5. Commit → show receipt preview → print.

### Hold / recall
- Hold saves cart with `status='held'` (no receipt number, no stock deduction). Recall loads it back into the cart.

### Void (LOCKED — practical retail flow)
- **Before payment**: cashier may remove items, change qty, or cancel the cart freely (nothing saved).
- **After payment**: **full void only** (no partial). Re-ring the correct sale as a new receipt.
- Cashier clicks **Request void** in Sales history → picks reason (Wrong item, Wrong quantity, Customer cancelled, Wrong payment, Other + notes).
- **Admin approval dialog** appears on the same screen: admin enters username + password (supervisor override).
- An admin voiding their own sale must still re-enter their password. A cashier can never approve.
- On approve (one DB transaction): `sales.status='voided'`, insert `voids`, **return stock** to products, keep receipt number. Optional printed VOID slip.
- Allowed only for **same business day, before day close (Z reading)**. After close → "return/refund" (future feature, admin only).
- Every void is logged and appears in reports and Z reading.

### Day close (Z reading)
- Admin only, once per business date. Summarizes the day into `day_closes`, links sales via `day_close_id`. After close, that day's sales can't be voided.
- X reading = same summary on demand, without closing.

### Receipt layout (PrintDocument, width from settings 58/80mm)
```
        ASIATIC FOOD
  Centro 8, Aparri, Cagayan
        TIN: xxx-xxx-xxx
--------------------------------
OR-000123        12/11/2026 11:12
Cashier: Juan D.
--------------------------------
2 x Canton Noodles 227g    90.00
1 x Soy Sauce 1L           65.00
--------------------------------
Subtotal                  155.00
Discount (Senior)         -27.68
VATable Sales               0.00
VAT 12%                     0.00
VAT-Exempt Sales          110.71
TOTAL                     127.32
Cash                      200.00
Change                     72.68
--------------------------------
Senior ID: 12345  Name: M. Cruz
     Thank you, come again!
```
Reprints show **"REPRINT"**; void slips show **"VOID"**.

## 7. Screens

1. **Login** (built, client-approved; replaces the old "centered card") — website-style **two columns**: top bar (logo + store name, date pill, minimize/close capsule); **left** = "WELCOME BACK" + time-of-day greeting headline, Username, Password with show/hide, inline errors, Caps Lock hint, Log in, help line, store address footer; **right** = rounded gradient hero with a rotating shop saying ("Today's thought"), three highlights and a floating tilted receipt illustration. Entrance animation (form slides up, hero glides in). Hero hides on narrow windows. 5 wrong tries → 30 s lock. This layout is for the **login screen only**.
2. **Main shell** (built) — gradient sidebar + header on the canvas (date line + page title, user chip, window capsule) + content panel that swaps UserControls (`MainForm.ShowView(key)`, views cached; optional `IPageView.OnNavigatedTo` to reload). Menu filtered by role via `Services\RoleAccess`. Log out returns to the login screen.
3. **Dashboard (admin)** — KPI cards (Today, This week, This month, Transactions), recent transactions, low-stock alert, "New sale" button.
4. **Point of sale** — left: search box + category chips + product tile grid (name, price, stock badge). Right: cart (line, qty +/−, remove), discount button, totals block, **Pay** (primary), Hold, Recall, Cancel.
5. **Payment dialog** — total, method toggle (Cash / GCash), tendered + quick buttons, change, reference no., Confirm.
6. **Receipt preview** — PrintPreviewDialog, Print / Close.
7. **Sales history** — date filter, search receipt no., status filter, grid, detail panel, Reprint, Request void.
8. **Admin approval dialog** — reusable (void, manual discount).
9. **Products (admin)** — search, category filter, grid, Add/Edit drawer or dialog, deactivate (no hard delete if used in sales). Categories managed here too.
10. **Reports (admin)** — date range; daily sales, best sellers, sales by cashier, by payment method, VAT & discount summary, voids; X reading; Close day (Z reading); export CSV.
11. **Users (admin)** — list, add cashier/admin, reset password, activate/deactivate.
12. **Settings (admin)** — business info, TIN, VAT rate, receipt footer, paper width, receipt prefix, change own password.

## 8. Suggested project structure

```
AsiaticFood-POS/
  plan.md
  database/
    pos_db_schema.sql
    pos_db_seed.sql
  src/AsiaticPOS/           (VB.NET WinForms project)
    App.config
    Data/        Db.vb, UserRepo.vb, ProductRepo.vb, SaleRepo.vb, SettingsRepo.vb, ReportRepo.vb
    Models/      User.vb, Product.vb, CartItem.vb, Sale.vb ...
    Services/    AuthService.vb, LoginResult.vb, Session.vb, RoleAccess.vb (role table + screen keys),
                 PricingService.vb (VAT/discount math), CheckoutService.vb, VoidService.vb, ReceiptPrinter.vb
    UI/Theme/    (namespace AsiaticPOS.UI.Theming) Theme.vb (tokens, Dpi(), Mix/Ease), GradientPanel.vb,
                 NavItem.vb, HeaderBar.vb, WindowChrome.vb (WindowCapsule, CaptionButton, drag/resize),
                 RoundedButton.vb, Card.vb, InputBox.vb, Toast.vb
    UI/Forms/    LoginForm.vb, MainForm.vb, PaymentDialog.vb, AdminApprovalDialog.vb
    UI/Views/    PlaceholderView.vb (stand-in until a screen is built), DashboardView.vb, PosView.vb,
                 SalesView.vb, ProductsView.vb, ReportsView.vb, UsersView.vb, SettingsView.vb
```

Build notes: sizes in code are written at 100% and passed through `Theme.Dpi()` (the app is DPI-aware); forms use `AutoScaleMode.None`.

## 9. Build phases

| # | Phase | Done when |
|---|---|---|
| 0 | Project setup ✅ | Solution builds, MySql.Data installed, connection test succeeds against XAMPP |
| 1 | Database ✅ | `schema.sql` + `seed.sql` run cleanly in phpMyAdmin |
| 2 | Theme & shell ✅ | Theme module, GradientPanel sidebar, rounded buttons/cards, toast, MainForm swaps views |
| 3 | Login & roles ✅ | Hashed login, Session, sidebar filtered by role, log out |
| 4 | Products & categories ✅ | Admin CRUD, deactivate, image optional, low-stock level |
| 5 | Point of sale screen ✅ | Search, category chips, tiles, cart +/−/remove, live totals via PricingService |
| 6 | Discount, payment, checkout, receipt ✅ | Senior/PWD + manual (admin), Cash/GCash, transactional checkout, PrintPreview receipt, hold/recall |
| 7 | Sales history & void ✅ | Filters, details, reprint, request void + admin approval, stock returned, VOID slip |
| 8 | Dashboard ✅ | KPIs, recent transactions, low stock |
| 9 | Reports & day close ✅ | All reports, X reading, Z reading/day close, CSV export |
| 10 | Users & settings ✅ | User management, settings drive receipt and VAT |
| 11 | Polish & test ✅ | Empty states, shortcuts, validation, test checklist below passes |

### Test checklist (phase 11) — all 13 passed on 2026-12-11 (automated run against pos_db)
- [x] Cashier cannot open admin screens.
- [x] Sale with VATable + non-VATable items computes VAT correctly.
- [x] Senior/PWD discount: VAT removed, 20% off, ID saved and printed.
- [x] Cash less than total is blocked; change correct.
- [x] GCash without reference is blocked.
- [x] Selling more than stock is blocked.
- [x] Checkout failure mid-way rolls back (no partial sale).
- [x] Void needs admin credentials; cashier credentials rejected.
- [x] Void returns stock and keeps receipt number.
- [x] Void blocked after day close.
- [x] Receipt numbers sequential with no reuse.
- [x] Reprint shows "REPRINT".
- [x] Z reading totals match sales minus voids.

## 10. Client decisions log (final — phase prompts must not undo these)

| Date | Decision |
|---|---|
| 2026-12-11 | .NET Framework 4.8 WinForms. |
| 2026-12-11 | No standard Windows title bar; custom window capsule; all windows open maximized. |
| 2026-12-11 | Design must be unique vs the client's other systems; header sits on the canvas with a user chip. |
| 2026-12-11 | Sidebar stays exactly as built (flush gradient, "A" tile, white active pill, Log out at bottom). |
| 2026-12-11 | Toast is a pill centered at the top of the content area. |
| 2026-12-11 | Login is a website-style two-column screen with greeting + rotating sayings (login only, not the dashboard). |
| 2026-12-11 | Jade `#2E7D78` added as the one balance color; brown remains primary. |
| 2026-12-11 | UI should feel dynamic and polished: subtle motion (fades, slides), quality over plain/static. |
| 2026-12-11 | Phase 4 product rules: a product never sold may be **deleted** (confirm + admin password); once used in sales it can only be **deactivated** (reactivate any time). Categories: delete only when empty, otherwise turn off. Pictures are copied into `ProductImages\` next to the exe; `image_path` stores the relative path. Reusable dialogs: `DialogBase` / `ConfirmDialog` (dimmed backdrop, never MessageBox); grids: `ThemedGrid` (no visible scrollbar, wheel scrolls). |
| 2026-12-11 | Seed products have real sample pictures (openly licensed photos, 600x600) in `src\AsiaticPOS\ProductImages\`, copied next to the exe on build; credits in `ProductImages\CREDITS.md` (keep it with the app). Seed `image_path` points to them. |
| 2026-12-11 | Phase 5 POS: `Models\Cart` (never above stock), `Services\PricingService.Compute` (VAT-inclusive, rate from settings; senior/PWD + manual discount math already in place for Phase 6), `PosView` (tiles + cart + TotalsPanel). Pay currently shows a toast; **Phase 6 plugs the payment dialog into `PosView.Pay`**. Only sellable products show (product AND category active). |
| 2026-12-11 | Phase 6: receipt preview is the app's own `ReceiptPreviewDialog` (DialogBase + `PrintPreviewControl`, same engine as `PrintPreviewDialog`) so no Windows title bar appears; it shows the change to hand back beside the page. Print goes to the default printer with no pop-up. |
| 2026-12-11 | **Modern receipt** (client asked "make the receipt more modern"): black-only for thermal paper — rounded "A" tile, letter-spaced store name, small section labels with hairlines (ITEMS / SUMMARY / VAT), item name + amount with "qty × price" under it, **TOTAL in a black rounded pill**, VAT breakdown in small text, senior/PWD ID + name + signature in an outlined card, REPRINT / VOID as a black pill banner. Same content as the section 6 layout, new look; Segoe UI only. |
| 2026-12-11 | Senior/PWD math shown as Subtotal → Less VAT → 20% discount → Total (e.g. 155.00 → −16.61 → −27.68 → **110.71**; the section 6 sample's TOTAL 127.32 was a typo). Manual discount: cashier needs `AdminApprovalDialog` (admin username + password; cashier credentials refused); admin applies directly. |
| 2026-12-11 | Hold/recall: held orders are visible to every user (labelled with who held them); Recall needs an empty cart; recalling then paying, holding again or clearing removes the held copy. Discarding a held order needs a confirmation only (nothing was charged). |
| 2026-12-11 | Phase 7 Sales: date chips (Today / Yesterday / Last 7 days / Last 30 days / All time) instead of a calendar picker, receipt-number search, status chips (All / Completed / Voided), grid + detail panel. Held orders never appear in history. Cashier sees and can request voids for own sales only. Voided sales keep their row (struck-through total, red "Voided" pill); their Reprint button prints the VOID slip instead. |
| 2026-12-11 | Void flow as locked in section 6: reason tiles (none preselected; "Other" needs notes) → `AdminApprovalDialog` on the same screen (an admin's own username is prefilled but the password is always typed) → `VoidService` re-checks every rule inside one transaction with the sale row locked (completed, same day by DB date, no `day_close_id`, no `day_closes` row for that date, approver is an active admin), sets `voided`, inserts `voids`, returns stock, keeps the receipt number → optional VOID slip (shows reason, notes, requested/approved by, time). |
| 2026-12-11 | Phase 8 Dashboard: greeting + **New sale** (primary) + refresh; four KPI stat tiles — Today, This week (weeks start Monday), This month, Transactions — each with value, change vs a named period (▲/▼ + %, green/red; "vs yesterday", "vs same days last week/month"), and a 12-bar trend (past periods muted, current period jade; hover a bar for its number). Net sales = completed sales only (voids excluded). Recent transactions (8, click → Sales) and Low stock (out-of-stock first, meter = stock ÷ alert level, click → Products). Refreshes on open and every minute while visible. |
| 2026-12-11 | **Logo** (client: "use the logo in the Logo folder"): `Logo\asiatic-food-symbol.svg` replaces the "A" monogram everywhere — sidebar tile (tile kept, symbol inside), login top bar (white tile with border), login receipt illustration, every printed receipt/slip (black with a white ring on the swoosh for thermal printing). Drawn from the SVG's path data by `UI\Theme\BrandMark.vb` (WinForms can't load SVG). |
| 2026-12-11 | Phase 9 Reports: date chips (Today, Yesterday, This week, This month, Last month, This year); summary card (net, receipts, discounts + VAT removed, VAT, voids; day open/closed for one-day ranges); tabs Daily sales · Best sellers · Cashiers · Payments · VAT & discounts · Voids · Z readings; Export CSV saves the visible tab (UTF-8 with BOM, formula-safe). Double-click a day → its X/Z reading. Net = completed sales; voids reported separately (Z: net = all paid − voids). |
| 2026-12-11 | Close day (Z reading): admin + own password; pick an open business date (today first, or a forgotten past day); one transaction locks that date's sales, inserts `day_closes`, sets `sales.day_close_id` (completed and voided). Afterwards **voids and new sales are blocked for that date** (checkout says "New sales start tomorrow"). Z slip prints with the same modern layout. Held orders are untouched. |
| 2026-12-11 | Log out asks for confirmation (client request); warns when the selling screen still has an unpaid order. |
| 2026-12-11 | Phase 10 Users: search, Active / Turned off / All, Add user (name, username, role, password ×2), row actions Edit · Reset password · Turn off/on. Users are never deleted (sales point to them). Rules: usernames 3–50 of letters/digits/. _ -, unique; passwords ≥ 6 chars and not the username; nobody turns off or demotes themselves; at least one active admin always remains (checked in a transaction). Reset password needs the admin's own password; turned-off users can't log in. Role shown as an icon tile (not an initials avatar). |
| 2026-12-11 | Phase 10 Settings: store name, TIN (BIR format 123-456-789[-000]), address, email (optional, not printed), VAT rate 0–30%, receipt prefix (1–8 letters/digits/dashes; shows the next number, the counter itself is never edited here), paper width 58/80 mm, footer. Live sample-receipt preview redraws as you type using the typed VAT rate. Save / Undo changes; unsaved edits are kept when you leave the screen. "Your password" card → change own password (current + new ×2). Saved settings drive every receipt and the VAT math (selling screen reloads them when opened). |
| 2026-12-11 | Phase 11 polish: every click target ≥ 40px (icon buttons, grid row actions, chips; cart −/+/bin keep 30px circles with 40px hit areas). Shortcuts: **F2** search (POS, Sales, Products, Users), **F12** Pay on POS and opens POS from any screen, **Esc** closes dialogs, clears a search, and on POS with an empty search asks to cancel the order. Validation: cash received capped at ₱1,000,000 and 2 decimals; user, settings and product saves check the signed-in role in the service layer too (not only the hidden screen). |
| 2026-12-11 | **Database backup** (client request) in Settings → "Back up now": saves all of pos_db to one .sql file (default folder Documents\Asiatic Food Backups, name asiatic-food-pos-YYYY-MM-DD-HHmm.sql) using the server's own mysqldump; shows the last backup time/file (settings keys last_backup_at / last_backup_file) and opens the folder. Restore = import the file in phpMyAdmin (no in-app restore yet). Admin only. |
| Open | Seed says admin "must change" the default password, but `users` has no column for it. Not enforced yet — waiting for the client's choice. |
