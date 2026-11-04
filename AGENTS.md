# SaveItForPantry — Agent Guidelines

Private self-hosted Blazor Server app for managing one household pantry, product catalog (UPC), storage locations, and shopping lists.

## Stack

- .NET 10 / Blazor Interactive Server
- MudBlazor 9 + Extensions.MudBlazor.StaticInput
- EF Core + MySQL (`Microting.EntityFrameworkCore.MySql`)
- ASP.NET Identity (cookie auth; email confirmation disabled for private self-host)
- Nanoid for `LocationItem.ShortId`
- Browser barcode scanning via `html5-qrcode` (`wwwroot/js/scanner.js`)

## Architecture

| Layer | Location | Notes |
|--------|----------|--------|
| UI | `SaveItForPantry/Components/{Items,Locations,ShoppingLists,Pages,Layout,Account}/` | Feature folders; pages use `@attribute [Authorize]` |
| Services | `SaveItForPantry/Services/` | `ItemService`, `LocationService`, `ShoppingListService` — scoped, own all business logic |
| Data | `SaveItForPantry/Data/` | EF entities + `ApplicationDbContext` |
| Startup | `SaveItForPantry/Program.cs` | MudBlazor, Identity, MySQL, named `upc` HttpClient |

### Domain models

- **ItemData** — product catalog entry (UPC + metadata/image/offers)
- **Location** / **LocationItem** — pantry storage with quantity, expiration, short ID
- **ShoppingList** / **ShoppingListItem** — lists with quantity + in-cart flag

This app is intentionally single-household: data is not scoped per user. Auth gates access; it does not isolate inventories.

## Patterns to follow

### Services

- Inject `ApplicationDbContext` (and `IHttpClientFactory` only in `ItemService`).
- Prefer merge-on-add:
  - Locations: same location + item + expiration → increase quantity (`AddItemToLocationAsync`)
  - Shopping lists: same list + item → increase quantity
- Use `ItemService.SaveAsync` for create-or-update (`Id == 0` creates).
- `ItemData.Upc` is unique (`varchar(64)`). Duplicate creates throw `InvalidOperationException` — surface via snackbar.
- UPC lookup: check local DB first, then `https://api.upcitemdb.com/` trial API; persist on success; return `null` on not found / HTTP / JSON errors (log with `ILogger`).
- Edit dialogs work on local drafts so Cancel does not mutate tracked EF entities.

### MudBlazor

- Providers live in `MainLayout`: theme, popover, dialog, snackbar.
- Dialogs use `[CascadingParameter] IMudDialogInstance` and `DialogResult.Ok` / `Cancel`.
- Await results with null-safe checks: `if (result is { Canceled: false })`.
- Prefer `async Task` handlers (not `async void`).
- Use `MudNumericField` for numeric values; `MudDatePicker` for dates.
- Scripts load from `App.razor` (`scanner.js`, `print.js`) — do not embed `<script>` tags in components.
- `ScanBarcodeDialog` implements `IAsyncDisposable` and always stops the scanner on close/cancel.

### UI flows

1. **Add product** — dialog flow (`AddItemFlowDialog` / scan / API search) or page `/items/new`.
2. **Add to location** — pick existing product (or create via API dialog), quantity, optional expiration.
3. **Use last unit** — offer shopping-list add, plain remove, or cancel.
4. **Store from shopping list** — pick location/qty/expiration; merge into location; reduce or remove list line.
5. **Delete product** — warn that cascade removes location + shopping-list references.

### Config / run

```bash
cd SaveItForPantry
dotnet run
dotnet ef database update
```

- Connection string: `appsettings.json` / user secrets / env (samples in repo are placeholders).
- Named HttpClient: `upc` → `https://api.upcitemdb.com/`
- Migrations under `SaveItForPantry/Migrations/`
- After pulling schema changes: `dotnet ef database update` (includes unique `ItemData.Upc`)

## Do / don’t

- **Do** keep business logic in services; keep dialogs thin.
- **Do** HtmlEncode user-facing strings when building print HTML; call `printHtml` from JS.
- **Do** show not-found states when route IDs are missing (never leave “Loading…” forever).
- **Don’t** re-create an `ItemData` row that `GetUpcDataByUpcAsync` already saved — call `SaveAsync` instead.
- **Don’t** add a second “always insert” location-add API; use `AddItemToLocationAsync`.
- **Don’t** treat this as a multi-tenant SaaS unless ownership is designed in intentionally.
