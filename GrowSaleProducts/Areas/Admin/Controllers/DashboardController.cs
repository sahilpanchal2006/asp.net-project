using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.AllStaff)]
public class DashboardController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        // Design & Production staff get a job list instead of the business figures.
        if (!User.IsInRole(AppRoles.Admin)) return await MyWork();

        ViewBag.TotalEnquiries = await db.Enquiries.CountAsync();
        ViewBag.NewEnquiries = await db.Enquiries.CountAsync(x => x.Status == "New");
        ViewBag.ContactedEnquiries = await db.Enquiries.CountAsync(x => x.Status == "Contacted");
        ViewBag.QuotedEnquiries = await db.Enquiries.CountAsync(x => x.Status == "Quoted");
        ViewBag.CompletedEnquiries = await db.Enquiries.CountAsync(x => x.Status == "Completed");
        ViewBag.OpenEnquiries = (int)ViewBag.NewEnquiries + (int)ViewBag.ContactedEnquiries;

        ViewBag.ServicesCount = await db.ServiceItems.CountAsync();
        ViewBag.WorksCount = await db.PortfolioWorks.CountAsync();
        ViewBag.ActiveOrders = await db.Orders.CountAsync(x => x.Stage != OrderStages.Delivered && x.Stage != OrderStages.Cancelled);
        ViewBag.QuotesAwaiting = await db.Quotations.CountAsync(x => x.Status == QuoteStatuses.Sent);

        // SQLite stores decimals as text and cannot total them, so totals are worked out in C#.
        var invoices = await db.Invoices.AsNoTracking().Include(x => x.Payments).ToListAsync();
        ViewBag.Outstanding = invoices.Sum(x => x.Balance);
        var thisMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        ViewBag.RevenueThisMonth = invoices.SelectMany(x => x.Payments).Where(x => x.PaidOn >= thisMonth).Sum(x => x.Amount);

        var materials = await db.Materials.AsNoTracking().ToListAsync();
        ViewBag.LowStock = materials.Where(x => x.IsLow).ToList();

        ViewBag.LatestEnquiries = await db.Enquiries
            .AsNoTracking()
            .Include(x => x.ServiceItem)
            .OrderBy(x => x.Status == "New" ? 0 : x.Status == "Contacted" ? 1 : 2)
            .ThenByDescending(x => x.CreatedAt)
            .Take(8)
            .ToListAsync();

        ViewBag.OldestOpenEnquiry = await db.Enquiries
            .AsNoTracking()
            .Include(x => x.ServiceItem)
            .Where(x => x.Status == "New" || x.Status == "Contacted")
            .OrderBy(x => x.CreatedAt)
            .FirstOrDefaultAsync();

        ViewBag.UrgentRequests = await db.Enquiries
            .AsNoTracking()
            .Include(x => x.ServiceItem)
            .Where(x => x.ExpressApprovalStatus == ExpressApprovalStatuses.Pending)
            .OrderBy(x => x.RequestedCompletionDate)
            .ToListAsync();

        return View();
    }

    private async Task<IActionResult> MyWork()
    {
        var userId = User.UserId();
        var isDesignAndProd = User.IsDesignAndProduction();
        var jobs = await db.Orders.AsNoTracking()
            .Where(x => x.DesignerId == userId || x.ProductionStaffId == userId || (x.DesignerId == null && x.ProductionStaffId == null))
            .Where(x => x.Stage != OrderStages.Delivered && x.Stage != OrderStages.Cancelled)
            .OrderBy(x => x.Priority == OrderPriorities.SuperExpress ? 0 : x.Priority == OrderPriorities.Express ? 1 : 2)
            .ThenBy(x => (x.ConfirmedCompletionDate ?? x.RequestedCompletionDate ?? x.DueDate) == null ? 1 : 0)
            .ThenBy(x => x.ConfirmedCompletionDate ?? x.RequestedCompletionDate ?? x.DueDate)
            .ToListAsync();
        ViewBag.Overdue = jobs.Count(x => x.IsOverdue);
        ViewBag.IsDesigner = true; // enable design proof uploading & viewing
        ViewBag.IsDesignAndProd = true;
        var materials = await db.Materials.AsNoTracking().ToListAsync();
        ViewBag.LowStock = materials.Where(x => x.IsLow).ToList();
        return View("MyWork", jobs);
    }

    // Read by Chart.js on the dashboard, so the charts always match the database.
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> ChartData()
    {
        var stages = OrderStages.Path;
        var counts = await db.Orders.AsNoTracking()
            .Where(x => stages.Contains(x.Stage))
            .GroupBy(x => x.Stage)
            .Select(group => new { Stage = group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.Stage, x => x.Count);

        var points = stages.Select(stage => counts.GetValueOrDefault(stage, 0)).ToArray();
        return Json(new { labels = stages, counts = points });
    }
}
