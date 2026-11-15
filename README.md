# Save It For Pantry

A small, self-hosted web app for keeping track of one household's pantry: what you have, where it is, when it expires, and what you need to buy.

Built with .NET 10, Blazor (Interactive Server), MudBlazor, and MySQL.

> This is a personal project for a single household. Everyone who can sign in sees and edits the same pantry. Accounts control *who can get in*; they don't separate inventories.

## Features

**Products (Items)**
- Product catalog keyed by UPC, with title, brand, description, size, category, image, and price/offer info.
- Look up a UPC: the app checks your own catalog first, then the free [UPCitemdb](https://www.upcitemdb.com/) trial API, and saves what it finds.
- Scan barcodes with your phone or laptop camera (via `html5-qrcode`), paste a code, or type one in.
- Create and edit products by hand when a barcode isn't in the API. On the edit form you can re-query the API and preview the result before applying it.
- Each UPC can only exist once in the catalog.
- Deleting a product warns you first, since it also removes that product from every location and shopping list.

**Locations**
- Set up storage locations (pantry, chest freezer, garage shelf, …).
- Add products with a quantity and an optional expiration date. Adding the same product with the same expiration date to a location increases the quantity instead of making a duplicate row.
- Each stored entry gets a short ID, so you can match a physical container to its record.
- Print a small label (60 × 24 mm) with the product name, quantity, dates, location, and short ID.
- **Use** takes one unit off. When you use the last one, the app offers to add it to a shopping list.

**Shopping lists**
- Keep as many lists as you like. Add items by search or barcode scan; adding an item that's already on the list increases its quantity.
- Mark items as in the cart, and print the list.
- **Store** moves a purchased item straight into a location (with quantity and expiration) and reduces or removes the list line.

**Dashboard**
- Your shopping lists, anything expired or expiring in the next 28 days, and item counts per location.

**Accounts and household members**
- The first person to register becomes the household admin. After that, public registration closes.
- Admins add other members from **Household** in the menu (email + temporary password), can make other members admins, and can remove members. The app always keeps at least one admin.
- Members can change their password and set up two-factor authentication from their account page.
- There is no outgoing email. Email confirmation and email-based password reset aren't used, so if someone forgets their password, an admin removes them and adds them again with a new temporary password.

## Tech stack

| Area | What's used |
|------|-------------|
| Runtime | .NET 10, ASP.NET Core Blazor (Interactive Server) |
| UI | MudBlazor 9, Extensions.MudBlazor.StaticInput (Identity pages), Font Awesome icons |
| Data | EF Core 10 with MySQL (`Microting.EntityFrameworkCore.MySql`) |
| Auth | ASP.NET Core Identity, cookie authentication, `Admin` role |
| Other | Nanoid (short IDs), `html5-qrcode` (camera scanning), UPCitemdb API |

## Project layout

```
SaveItForPantry/
  Components/
    Items/          product list, details/edit page, add/scan/API search dialogs
    Locations/      locations, location details, add/edit item dialogs, label printing
    ShoppingLists/  lists, list details, add/edit/store dialogs, list printing
    Pages/          dashboard, error page
    Account/        Identity pages, including Manage/Users (household members)
    Layout/         main layout and navigation
  Services/         ItemService, LocationService, ShoppingListService, HouseholdUserService
  Data/             EF Core entities and ApplicationDbContext
  Migrations/       EF Core migrations
  wwwroot/js/       scanner.js (barcode scanning), print.js (printing)
  Program.cs        startup and service registration
```

Business logic lives in the services; components and dialogs stay thin. See [AGENTS.md](AGENTS.md) for coding conventions.

## Running locally

### Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- MySQL 8 (or a compatible MariaDB)
- The EF Core CLI: `dotnet tool install --global dotnet-ef`

### 1. Create the database and user

```sql
CREATE DATABASE SaveItForPantry;
CREATE USER 'SIFP'@'localhost' IDENTIFIED BY 'choose-a-password';
GRANT ALL PRIVILEGES ON SaveItForPantry.* TO 'SIFP'@'localhost';
FLUSH PRIVILEGES;
```

### 2. Set the connection string

The value in `appsettings.json` is only a placeholder. For development, use user secrets so the real password stays out of the repository:

```bash
cd SaveItForPantry
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost;Database=SaveItForPantry;Uid=SIFP;Pwd=choose-a-password"
```

You can also set the environment variable `ConnectionStrings__DefaultConnection`.

### 3. Apply migrations and run

```bash
dotnet ef database update
dotnet run --launch-profile https
```

Open https://localhost:7266 and register. That first account is the household admin.

> Camera scanning only works over HTTPS (or on `localhost`), because browsers only allow camera access on secure pages.

Run `dotnet ef database update` again whenever you pull changes that add migrations.

## Deploying (Ubuntu + NGINX example)

This is one way to host it on a Linux server. Adjust paths, users, and domains to suit.

### 1. Install prerequisites

- Install the **ASP.NET Core 10 runtime** on the server (and the SDK wherever you build). Follow Microsoft's [Install .NET on Linux](https://learn.microsoft.com/dotnet/core/install/linux) guide for your distribution.
- Install MySQL and create the database and user as shown above.
- Install NGINX, plus Certbot for HTTPS.

### 2. Publish the app

From the repository (on the server or on your machine):

```bash
dotnet publish SaveItForPantry/SaveItForPantry.csproj -c Release -o ./publish
```

Copy `./publish` to the server, for example to `/var/www/saveitforpantry`.

### 3. Apply the database schema

From a machine that has the source and can reach the database:

```bash
cd SaveItForPantry
dotnet ef database update --connection "Server=...;Database=SaveItForPantry;Uid=SIFP;Pwd=..."
```

Or build a standalone migration bundle and run it on the server:

```bash
dotnet ef migrations bundle --self-contained -r linux-x64 -o efbundle
```

```bash
./efbundle --connection "Server=localhost;Database=SaveItForPantry;Uid=SIFP;Pwd=..."
```

### 4. Run it as a systemd service

Create `/etc/systemd/system/saveitforpantry.service`:

```ini
[Unit]
Description=Save It For Pantry
After=network.target mysql.service

[Service]
WorkingDirectory=/var/www/saveitforpantry
ExecStart=/usr/bin/dotnet /var/www/saveitforpantry/SaveItForPantry.dll
Restart=always
RestartSec=10
User=www-data
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:5000
Environment=ConnectionStrings__DefaultConnection=Server=localhost;Database=SaveItForPantry;Uid=SIFP;Pwd=choose-a-password

[Install]
WantedBy=multi-user.target
```

```bash
sudo systemctl daemon-reload
```

```bash
sudo systemctl enable --now saveitforpantry
```

View logs with `sudo journalctl -u saveitforpantry -f`.

### 5. Put NGINX in front

Blazor Server keeps a live WebSocket connection to the browser, so the proxy must pass WebSocket upgrades through. In `/etc/nginx/sites-available/saveitforpantry`:

```nginx
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}

server {
    listen 80;
    server_name pantry.example.com;

    location / {
        proxy_pass         http://127.0.0.1:5000;
        proxy_http_version 1.1;
        proxy_set_header   Upgrade $http_upgrade;
        proxy_set_header   Connection $connection_upgrade;
        proxy_set_header   Host $host;
        proxy_set_header   X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header   X-Forwarded-Proto $scheme;
        proxy_cache_bypass $http_upgrade;
        proxy_read_timeout 1h;
    }
}
```

Enable the site, then add HTTPS (needed for camera scanning):

```bash
sudo ln -s /etc/nginx/sites-available/saveitforpantry /etc/nginx/sites-enabled/
```

```bash
sudo nginx -t && sudo systemctl reload nginx
```

```bash
sudo certbot --nginx -d pantry.example.com
```

Then open the site and register the first (admin) account right away, since registration is open until someone does.

## Notes

- **UPC lookups** use UPCitemdb's free trial endpoint, which has a small daily request limit. Products you've already looked up are served from your own database.
- **Printing** opens a new browser window, so allow pop-ups for the site.
- **Backups:** everything lives in the MySQL database, so a regular `mysqldump` covers it.

## License

No license has been chosen yet. Source: [github.com/webluke/SaveItForPantry](https://github.com/webluke/SaveItForPantry).
