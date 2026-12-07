# Grow Sale Products

ASP.NET Core MVC (.NET 8) website for Grow Sale Products, using Entity Framework Core, SQL Server (production), SQLite (development) and ASP.NET Core Identity.

The site runs the whole business process of a print shop, from a visitor's first enquiry to delivery, payment and a customer review.

## User roles

| Role | Who | What they can do |
| --- | --- | --- |
| Visitor | Anyone, no login | Browse services and works, use the price estimator, track an order with its number and phone number, register. Must log in to send an enquiry |
| Customer | Registers on the site | Everything a visitor can, plus send enquiries, answer quotations, approve or reject design proofs, follow orders, message staff, view invoices, review delivered orders, check designs, and create designs in the Design Studio |
| Designer | Added by Admin | See only assigned jobs and the designs and print checks on them, upload proofs, message customers, manage portfolio works |
| Production Staff | Added by Admin | See only assigned jobs and their designs, see priority and deadlines, move jobs through production, record materials used, adjust inventory. Cannot change priority or charges |
| Admin | Seeded | Everything: enquiries, urgent request decisions, quotations, all orders and assignment, invoices and payments, inventory, reports and CSV export, website content, Design Studio Management, Express Printing settings, users and roles, audit log |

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

## Design system

The whole site uses a Bauhaus style, set in one file: `wwwroot/css/bauhaus.css`. It loads last on the public site, staff portal and design editor, so it decides how every page looks. To change a colour, edit the tokens at the top of that file.

| Token | Value | Used for |
| --- | --- | --- |
| Red | `#C8281C` | Main actions, links, current step |
| Blue | `#1A4E9E` | Secondary accents, focus outlines |
| Yellow | `#F5B700` | Highlights and hover states |
| Ink | `#161616` | Text, 2 px lines, table headers, sidebar |
| Cream | `#F4ECDC` | Page background |
| Paper | `#FFFDF6` | Cards and form fields |
| Green | `#1F7A4A` | Success states only, so "Print Ready" stays clear |

Type is Jost, a geometric sans-serif from Google Fonts. Main headings are uppercase. Corners are square and surfaces flat, with no gradients on interface elements or soft shadows. Circles are kept for true circles such as step numbers.

Print pages have their own matching styles in `Views/Shared/_PrintStyles.cshtml`, because they load no other stylesheet.

## Print Design Checker

`/DesignChecker` (login required). Customers upload a JPG, JPEG, PNG, WEBP or PDF of up to 25 MB, choose how it will be printed, and get a Print Ready, Needs Attention or Not Recommended result that they can download as a PDF report or attach to an enquiry. Admin and the assigned designer can read the results.

| Check | How it works |
| --- | --- |
| File type | The file's first bytes must agree with its extension, then the image is decoded |
| Effective DPI | Pixels divided by the print size, taking the lower of width and height. For Studio designs, it comes from the lowest-resolution image placed in the design |
| Proportions | File ratio against the print ratio, also allowing for the print size plus bleed |
| Blur | Variance of the Laplacian over small tiles, scored on the sharpest tenth, so plain backgrounds do not count as blur |
| Transparency | Reads the alpha channel |
| Safe margin | Looks for strong edges within the margin. This is an estimate: a photo reaching the edge can also trigger it |
| Bleed | Compares proportions with the print size plus bleed. On PDFs, looks for trim and bleed boxes |
| PDF | Page size, page count and largest embedded image are read. Blur, transparency and edges are not measured on PDFs, and the page says so |
| Colour profile | **Not analysed.** The report says so and makes no CMYK claim |

DPI targets, bleed, margins, preferred formats and thresholds are set per printing type in the `PrintChecker` section of `appsettings.json`.

## Design Studio

`/DesignStudio` offers two options. **Choose a Predefined Design** opens a gallery with filters, search, popular and recently added templates. **Build Your Own Design** asks for category, product type, size, unit and orientation first. Both use the same browser editor (`wwwroot/js/design-studio.js`, built on Fabric.js): text, images and logos, cropping, shapes, backgrounds, layers, undo and redo, copy and paste, zoom, front and back sides, and full-screen, actual-size and on-the-product previews.

Designs are saved under **My Designs**. Check Print Quality uses the checker above, and Submit for Printing opens the normal enquiry form with the design attached, after which the usual quotation, order and proof steps apply. A submitted or approved design cannot be edited: **New revision** makes a new draft and leaves the original as it was.

Admins manage all of this under **Design Studio Management**: categories, templates and their visual editor, activation, customer designs, and checker results. No code changes are needed to add a template.

## Express Printing

The enquiry form offers Standard, Express and Super Express. An urgent request needs admin approval: approve, reject with a reason, suggest another date (the customer can accept or decline), or convert to standard. Completion dates are never promised automatically.

Charges are set under **Express Printing** in the admin panel, along with on/off switches, minimum order amounts, estimated processing days and availability rules (earliest date, maximum open jobs, Sunday completion). The server copies the percentage onto the quotation when it is saved, so a later settings change cannot alter a price already sent. A quotation cannot be sent while its urgent request is undecided.

```
Base printing cost   ₹5,000
Express charge (15%)   ₹750
Subtotal             ₹5,750
GST (18%)            ₹1,035
Final amount         ₹6,785
```

The order keeps the priority (`NORMAL`, `EXPRESS`, `SUPER EXPRESS`), sorts by it, and shows time left and overdue warnings on staff pages and the Production Schedule. An admin can override the priority, which changes the queue but not the price. When a confirmed date changes, the customer is notified and the order page says so.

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
- `Services/` contains the order workflow rules, notifications, audit log, CSV export, email, upload checks, the print analyzer and PDF report, Design Studio rules and Express Printing rules.
- `Controllers/` and `Views/` contain the public MVC pages, enquiry flow, order tracking, profile and notifications.
- `Areas/Admin/` is the staff portal shared by Admin, Designer and Production Staff: dashboards, enquiries, quotations, orders, invoices, inventory, reports, users and audit log, plus CRUD for service categories, services, portfolio work, testimonials and FAQs. Service categories cannot be deleted while services use them; service and portfolio images can be uploaded from the admin forms.
- `Areas/Customer/` is the customer portal: overview, quotations, orders, proofs, messages, invoices, reviews, My Designs and urgent request answers.
- `Areas/Identity/` contains login, registration, password recovery and the access denied page.
- `Controllers/Api/EnquiriesController.cs` exposes admin-authenticated JSON GET, POST and status PATCH endpoints under `/api/enquiries`.
- `wwwroot/images/` contains replaceable placeholder artwork.

The phone number, email, address and hours are configuration values in `appsettings.json`; replace the placeholders before a real deployment.

The site does not generate customer reviews. Add only verified customer feedback in the admin panel and approve it before publication.

Enquiries may include an optional company name and one reference attachment. Accepted attachments are JPG, JPEG, PNG, WEBP or PDF files up to 5 MB, and their contents must match their extension. New artwork files are stored outside the public web root and can be downloaded only by an administrator.

## Packages added for the design features

| Package | Licence | Used for |
| --- | --- | --- |
| SkiaSharp and its Linux native assets | MIT | Reading and measuring images |
| PDFsharp **6.2.4** | MIT | Reading uploaded PDFs and writing the analysis report |
| Fabric.js 5.3.0 (`wwwroot/lib/fabric`) | MIT | The browser design editor |

Keep PDFsharp on 6.2.x. Version 6.5 and later are AGPL-3.0 and refuse to run without a licence. The PDF report needs Arial, DejaVu Sans or Liberation Sans on the server.

## Production publish

Publish for IIS or Azure App Service with:

```powershell
dotnet publish .\GrowSaleProducts.csproj -c Release -o .\publish
```

Deploy the generated `publish` folder, configure the connection string and `ASPNETCORE_ENVIRONMENT=Production` in the hosting platform, and use a secret-managed admin password before going live.
