# Grow Sale Products

ASP.NET Core MVC (.NET 8) website for Grow Sale Products, using Entity Framework Core, SQL Server (production), SQLite (development) and ASP.NET Core Identity.

The site runs the whole business process of a print shop, from a visitor's first enquiry to delivery, payment and a customer review.

## User roles

| Role | Who | What they can do |
| --- | --- | --- |
| Visitor | Anyone, no login | Browse services and works, use the price estimator, track an order with its number and phone number, register. Must log in to send an enquiry |
| Customer | Registers on the site | Everything a visitor can, plus send enquiries, answer quotations, approve or reject design proofs, follow orders, message staff, view invoices, review delivered orders |
| Designer | Added by Admin | See only assigned jobs, upload proofs, message customers, manage portfolio works |
| Production Staff | Added by Admin | See only assigned jobs, move them through production, record materials used, adjust inventory |
| Admin | Seeded | Everything: enquiries, quotations, all orders and assignment, invoices and payments, inventory, reports and CSV export, website content, users and roles, audit log |

Roles are enforced on the server with `[Authorize(Roles = ...)]` on every controller. Designers and production staff are also checked per job in `OrderWorkflowService.CanAccess`, and customer pages filter every query by the logged-in user's id.

## Workflow

```
Enquiry -> Quotation (Draft -> Sent -> Accepted) -> Order -> Design proof -> Customer approval
        -> In Production -> Quality Check -> Ready for Pickup -> Delivered -> Customer review
                     Invoice and payments can be recorded at any point after the order exists
```

Each step sends an in-app notification to the people concerned and important actions are written to the audit log.

## Features added to the original brochure site

- Four login roles with role-based dashboards and menus, customer self-registration and account lockout after 5 failed logins
- Quotations with line items, GST, discount, validity date and a print or PDF view
- Orders with stage history, priority, due dates and staff assignment
- Design proof upload with versions, customer approval and change requests
- Invoices with partial payments, balance tracking and a print or PDF view (payments are recorded by staff; there is no online payment gateway)
- Raw material inventory with stock history, usage per job and low-stock alerts
- Order conversation between customer and staff, and a notification bell
- Dashboard charts (Chart.js), date-range reports and CSV export
- User management and an audit log
- Public order tracking, price estimator, sitemap.xml, robots.txt and friendly error pages
- A simple customer journey: a short quote form, a to-do list on the account page, plain order steps, design approval on the order page, and one-click order again

## Run locally

1. Install the .NET 8 SDK.
2. From this folder run `dotnet restore` and `dotnet run`.
3. Development uses `appsettings.Development.json`, which selects `growsale.db` and applies the checked-in EF Core migrations on startup. To recreate it, delete that file and run again.

### Default logins

These accounts are created on first run from `DefaultUsers` in `appsettings.json`, which also holds their passwords. Each password is applied once per database, so changing it on the Profile page is kept. Customers create their own accounts by registering on the site.

| Role | Email |
| --- | --- |
| Admin | `sahilpanchal2803@gmail.com` |
| Designer | `modijaydeep2@gmail.com` |
| Production Staff | `productsgrowsale@gmail.com` |

### Sample data

The database starts with no customers, enquiries or orders. To fill a test database with sample jobs and demo accounts, set `Demo:Enabled` to `true` in `appsettings.Development.json`. Keep it `false` for real use.

Suggested demonstration: register a customer and send an enquiry, then as admin create and send a quotation, as the customer accept it, as admin convert it to an order and assign the team, as the designer upload a proof, as the customer approve it, as production move it to Ready, and as admin deliver and invoice it. Finish with the customer's review, then approve it as admin.

## SQL Server and migrations

Production selects SQL Server through `DatabaseProvider: "SqlServer"` in `appsettings.json`. Set `ConnectionStrings:DefaultConnection` to the SQL Server instance used by the deployment; do not commit production credentials. For example:

```json
"ConnectionStrings": {
  "DefaultConnection": "Server=localhost;Database=GrowSaleProducts;Trusted_Connection=True;TrustServerCertificate=True"
},
"DatabaseProvider": "SqlServer"
```

Apply migrations before starting the production site:

```powershell
dotnet ef database update --project .\GrowSaleProducts.csproj
```

For a new schema change, create and apply a migration with `dotnet ef migrations add MigrationName`, then deploy the updated application and run `dotnet ef database update`.

Move the `DefaultUsers` passwords to a secret store before any real deployment. To create the configured admin account or reset its password locally, run this command from the project folder on a trusted computer or server with access to the configured database:

```cmd
dotnet run --launch-profile http -- --reset-admin-password
```

The command prompts for the new password twice without echoing it. It creates the configured admin account if it does not exist, or replaces its password if it does. Passwords must be at least 8 characters and include uppercase, lowercase and a number. The configured admin email is `sahilpanchal2803@gmail.com`; override `Admin:Email` through the hosting platform configuration if it changes.

Password recovery uses a six-digit email code that expires after 15 minutes and allows up to 10 guesses. Configure Gmail SMTP with `Email:From`, `Email:Smtp:Host`, `Email:Smtp:Port`, and `Email:Smtp:UserName`; store `Email:Smtp:Password` in .NET User Secrets for local development or the deployment platform's secret manager for production. For local development, run `dotnet user-secrets set "Email:Smtp:Password" "<Gmail app password>"`. New website enquiries are saved even if notification email delivery is unavailable; delivery failures are recorded in the server log.

## Project areas

- `Models/` contains the business entities, workflow entities, form models, role names and validation rules.
- `Data/` contains the Identity DbContext, idempotent seed data and the Development-only demo data.
- `Services/` contains the order workflow rules, notifications, audit log, CSV export and email.
- `Controllers/` and `Views/` contain the public MVC pages, enquiry flow, order tracking, profile and notifications.
- `Areas/Admin/` is the staff portal shared by Admin, Designer and Production Staff: dashboards, enquiries, quotations, orders, invoices, inventory, reports, users and audit log, plus CRUD for service categories, services, portfolio work, testimonials and FAQs. Service categories cannot be deleted while services use them; service and portfolio images can be uploaded from the admin forms.
- `Areas/Customer/` is the customer portal: overview, quotations, orders, proofs, messages, invoices and reviews.
- `Areas/Identity/` contains login, registration, password recovery and the access denied page.
- `Controllers/Api/EnquiriesController.cs` exposes admin-authenticated JSON GET, POST and status PATCH endpoints under `/api/enquiries`.
- `wwwroot/images/` contains replaceable placeholder artwork.

The WhatsApp number, email, address and hours are configuration values in `appsettings.json`; replace the placeholders before a real deployment.

The site does not generate customer reviews. Add only verified customer feedback in the admin panel and approve it before publication.

Enquiries may include an optional company name and one reference attachment. Accepted attachments are JPG, JPEG, PNG, WEBP or PDF files up to 5 MB. New artwork files are stored outside the public web root and can be downloaded only by an administrator.

## Production publish

Publish for IIS or Azure App Service with:

```powershell
dotnet publish .\GrowSaleProducts.csproj -c Release -o .\publish
```

Deploy the generated `publish` folder, configure the connection string and `ASPNETCORE_ENVIRONMENT=Production` in the hosting platform, and use a secret-managed admin password before going live.
