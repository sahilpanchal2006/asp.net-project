using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Data;

// Sample logins and jobs for the project demonstration. It runs only when
// Demo:Enabled is true, and every name in it is clearly marked as demo data.
public static class DemoDataSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var users = services.GetRequiredService<UserManager<IdentityUser>>();
        var configuration = services.GetRequiredService<IConfiguration>();
        var environment = services.GetRequiredService<IWebHostEnvironment>();
        var password = configuration["Demo:Password"];
        if (string.IsNullOrWhiteSpace(password)) return;

        // DbSeeder has already created the default admin, who handles the sample jobs.
        var admin = await users.FindByEmailAsync(configuration["Admin:Email"] ?? "");
        if (admin is null) return;
        var designer = await EnsureUser(db, users, "designer@growsale.local", password, AppRoles.DesignAndProduction, "Demo Designer", "9000000002");
        var production = await EnsureUser(db, users, "production@growsale.local", password, AppRoles.DesignAndProduction, "Demo Production Staff", "9000000003");
        var customer = await EnsureUser(db, users, "customer@growsale.local", password, AppRoles.Customer, "Demo Customer", "9000000004");

        // Running twice must not duplicate anything, so business data is added only once.
        if (await db.Orders.AnyAsync()) return;

        var materials = new[]
        {
            new Material { Name = "Plastisol Ink - Black", Unit = "kg", QuantityInStock = 40, ReorderLevel = 10, CostPerUnit = 650 },
            new Material { Name = "Plastisol Ink - White", Unit = "kg", QuantityInStock = 6, ReorderLevel = 10, CostPerUnit = 700 },
            new Material { Name = "Cotton T-Shirts (Blank)", Unit = "pcs", QuantityInStock = 1200, ReorderLevel = 200, CostPerUnit = 140 },
            new Material { Name = "Non-Woven Fabric Roll", Unit = "metre", QuantityInStock = 800, ReorderLevel = 150, CostPerUnit = 18 },
            new Material { Name = "400 GSM Card Stock", Unit = "sheet", QuantityInStock = 150, ReorderLevel = 500, CostPerUnit = 12 },
            new Material { Name = "Frontlit Flex Roll", Unit = "sq ft", QuantityInStock = 2500, ReorderLevel = 400, CostPerUnit = 9 }
        };
        db.Materials.AddRange(materials);
        await db.SaveChangesAsync();

        var serviceList = await db.ServiceItems.AsNoTracking().ToListAsync();
        ServiceItem Service(string keyword) => serviceList.FirstOrDefault(x => x.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ?? serviceList[0];

        // Spread across recent months so the dashboard charts have something to show.
        var jobs = new (string Client, string? CustomerId, string Keyword, int Quantity, decimal Price, int MonthsAgo, string Stage, decimal PaidShare)[]
        {
            ("Demo Customer", customer.Id, "Business Cards", 1000, 3.5m, 5, OrderStages.Delivered, 1m),
            ("Demo Textile Client", null, "Apparel", 300, 180m, 4, OrderStages.Delivered, 1m),
            ("Demo Retail Client", null, "Stenciling", 2000, 14m, 3, OrderStages.Delivered, 1m),
            ("Demo Customer", customer.Id, "Invitation", 500, 45m, 2, OrderStages.Delivered, 1m),
            ("Demo Hotel Client", null, "Garment", 150, 220m, 1, OrderStages.Ready, 0.5m),
            ("Demo Customer", customer.Id, "Flex Banners", 20, 950m, 1, OrderStages.InProduction, 0.5m),
            ("Demo Customer", customer.Id, "Merchandise", 200, 160m, 0, OrderStages.ProofApproval, 0m),
            ("Demo School Client", null, "Silk Screen", 800, 22m, 0, OrderStages.InDesign, 0m),
            ("Demo Office Client", null, "Bill Books", 50, 240m, 0, OrderStages.Confirmed, 0m)
        };

        foreach (var job in jobs)
        {
            var service = Service(job.Keyword);
            var date = DateTime.Now.AddMonths(-job.MonthsAgo).AddDays(-10);
            var phone = job.CustomerId is null ? "9000000010" : "9000000004";

            var enquiry = new Enquiry { ClientName = job.Client, Phone = phone, Email = $"{job.Client.Replace(" ", ".").ToLowerInvariant()}@example.com", ServiceItemId = service.Id, Quantity = job.Quantity, Status = job.Stage == OrderStages.Delivered ? "Completed" : "Quoted", CustomerUserId = job.CustomerId, AssignedToUserId = admin.Id, CreatedAt = date, Message = "Demo enquiry." };
            db.Enquiries.Add(enquiry);
            await db.SaveChangesAsync();

            var quote = new Quotation { QuoteNumber = Guid.NewGuid().ToString("N"), EnquiryId = enquiry.Id, CustomerUserId = job.CustomerId, ClientName = job.Client, ClientPhone = phone, ClientEmail = enquiry.Email, Status = QuoteStatuses.Accepted, ValidUntil = date.AddDays(15).Date, CreatedAt = date.AddDays(1), CreatedBy = admin.Email };
            quote.Items.Add(new QuotationItem { ServiceItemId = service.Id, Description = service.Title, Quantity = job.Quantity, UnitPrice = job.Price });
            db.Quotations.Add(quote);
            await db.SaveChangesAsync();
            quote.QuoteNumber = $"QUO-{quote.CreatedAt:yyyy}-{quote.Id:D4}";

            var order = new Order { OrderNumber = Guid.NewGuid().ToString("N"), QuotationId = quote.Id, CustomerUserId = job.CustomerId, Title = service.Title, ClientName = job.Client, ClientPhone = phone, ClientEmail = enquiry.Email, Amount = quote.TaxableAmount, GstPercent = quote.GstPercent, Stage = job.Stage, DueDate = date.AddDays(12).Date, DesignerId = designer.Id, ProductionStaffId = production.Id, CreatedAt = date.AddDays(2) };

            // The history shows every step the job has already been through.
            var reached = Array.IndexOf(OrderStages.Path, job.Stage);
            for (var step = 0; step <= reached; step++)
                order.History.Add(new OrderStageHistory { Stage = OrderStages.Path[step], ChangedBy = "Demo data", ChangedAt = order.CreatedAt.AddDays(step) });
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            order.OrderNumber = $"ORD-{order.CreatedAt:yyyy}-{order.Id:D4}";

            if (job.PaidShare > 0)
            {
                var invoice = new Invoice { InvoiceNumber = Guid.NewGuid().ToString("N"), OrderId = order.Id, IssueDate = order.CreatedAt.Date, DueDate = order.CreatedAt.Date.AddDays(15), Amount = order.Amount, GstPercent = order.GstPercent, GstAmount = order.GstAmount, Total = order.Total };
                invoice.Payments.Add(new Payment { Amount = Math.Round(invoice.Total * job.PaidShare, 2), Method = job.MonthsAgo % 2 == 0 ? "UPI" : "Bank Transfer", Reference = "DEMO", PaidOn = order.CreatedAt.Date.AddDays(3), RecordedBy = admin.Email });
                db.Invoices.Add(invoice);
                await db.SaveChangesAsync();
                invoice.InvoiceNumber = $"INV-{invoice.IssueDate:yyyy}-{invoice.Id:D4}";
            }

            if (job.Stage == OrderStages.ProofApproval)
            {
                var fileName = await CopyDemoProof(environment);
                db.DesignProofs.Add(new DesignProof { OrderId = order.Id, Version = 1, FileName = fileName, DesignerNote = "Demo proof. Please check the colours and logo position.", UploadedBy = designer.Email });
                db.OrderMessages.Add(new OrderMessage { OrderId = order.Id, SenderName = admin.Email!, FromStaff = true, Body = "Your first proof is ready. Please review it when you can." });
                db.Notifications.Add(new Notification { UserId = customer.Id, Title = "Design proof ready", Message = $"Please review the proof for order {order.OrderNumber}.", Url = $"/Customer/Orders/Details/{order.Id}" });
            }
            await db.SaveChangesAsync();
        }

        // One quotation waiting for the customer, one still in draft, and one fresh lead,
        // so each step of the flow can be shown live during the demonstration.
        var sentQuote = new Quotation { QuoteNumber = Guid.NewGuid().ToString("N"), CustomerUserId = customer.Id, ClientName = "Demo Customer", ClientPhone = "9000000004", ClientEmail = customer.Email, Status = QuoteStatuses.Sent, Notes = "50% advance. Delivery within 10 working days of proof approval.", CreatedBy = admin.Email };
        sentQuote.Items.Add(new QuotationItem { ServiceItemId = Service("Apparel").Id, Description = "Staff T-shirts with chest logo", Quantity = 250, UnitPrice = 210 });
        sentQuote.Items.Add(new QuotationItem { ServiceItemId = Service("Stenciling").Id, Description = "Printed carry bags", Quantity = 1000, UnitPrice = 12 });
        var draftQuote = new Quotation { QuoteNumber = Guid.NewGuid().ToString("N"), ClientName = "Demo Walk-in Client", ClientPhone = "9000000011", CreatedBy = admin.Email };
        draftQuote.Items.Add(new QuotationItem { ServiceItemId = Service("Flatbed").Id, Description = Service("Flatbed").Title, Quantity = 100, UnitPrice = 85 });
        db.Quotations.AddRange(sentQuote, draftQuote);
        db.Enquiries.Add(new Enquiry { ClientName = "Demo New Lead", Phone = "9000000012", Email = "new.lead@example.com", ServiceItemId = Service("Serigraphy").Id, Quantity = 500, Message = "Demo enquiry. Please share a price for 2-colour printing.", Status = "New" });
        await db.SaveChangesAsync();
        sentQuote.QuoteNumber = $"QUO-{sentQuote.CreatedAt:yyyy}-{sentQuote.Id:D4}";
        draftQuote.QuoteNumber = $"QUO-{draftQuote.CreatedAt:yyyy}-{draftQuote.Id:D4}";
        db.Notifications.Add(new Notification { UserId = customer.Id, Title = "New quotation", Message = $"Quotation {sentQuote.QuoteNumber} is ready for your review.", Url = $"/Customer/Quotes/Details/{sentQuote.Id}" });
        await db.SaveChangesAsync();
    }

    private static async Task<IdentityUser> EnsureUser(ApplicationDbContext db, UserManager<IdentityUser> users, string email, string password, string role, string fullName, string phone)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is not null) return user;

        user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(Environment.NewLine, result.Errors.Select(error => error.Description)));
        await users.AddToRoleAsync(user, role);
        db.UserProfiles.Add(new UserProfile { UserId = user.Id, FullName = fullName, Phone = phone });
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<string> CopyDemoProof(IWebHostEnvironment environment)
    {
        var directory = Path.Combine(environment.ContentRootPath, "uploads", "proofs");
        Directory.CreateDirectory(directory);
        const string fileName = "demo-proof.webp";
        var target = Path.Combine(directory, fileName);
        if (!File.Exists(target))
            await File.WriteAllBytesAsync(target, await File.ReadAllBytesAsync(Path.Combine(environment.WebRootPath, "images", "catalog", "merchandise.webp")));
        return fileName;
    }
}
