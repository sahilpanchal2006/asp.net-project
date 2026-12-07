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
        // Designers and production staff get a job list instead of the business figures.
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

        return View();
    }

    private async Task<IActionResult> MyWork()
    {
        var userId = User.UserId();
        var isDesigner = User.IsInRole(AppRoles.Designer);
        var jobs = await db.Orders.AsNoTracking()
            .Where(x => isDesigner ? x.DesignerId == userId : x.ProductionStaffId == userId)
            .Where(x => x.Stage != OrderStages.Delivered && x.Stage != OrderStages.Cancelled)
            .OrderBy(x => x.DueDate)
            .ToListAsync();
        ViewBag.Overdue = jobs.Count(x => x.DueDate < DateTime.Today);
        ViewBag.IsDesigner = isDesigner;
        if (!isDesigner)
        {
            var materials = await db.Materials.AsNoTracking().ToListAsync();
            ViewBag.LowStock = materials.Where(x => x.IsLow).ToList();
        }
        return View("MyWork", jobs);
    }

    // Read by Chart.js on the dashboard, so the charts always match the database.
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> ChartData()
    {
        var months = Enumerable.Range(0, 6)
            .Select(offset => new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(offset - 5))
            .ToList();
        var from = months[0];

        var enquiryDates = await db.Enquiries.AsNoTracking().Where(x => x.CreatedAt >= from).Select(x => x.CreatedAt).ToListAsync();
        var payments = await db.Payments.AsNoTracking().Where(x => x.PaidOn >= from).Select(x => new { x.PaidOn, x.Amount }).ToListAsync();
        var byService = await db.Enquiries.AsNoTracking()
            .GroupBy(x => x.ServiceItem != null ? x.ServiceItem.Title : "Custom project")
            .Select(group => new { Label = group.Key, Count = group.Count() })
            .OrderByDescending(x => x.Count)
            .Take(6)
            .ToListAsync();
        var byStage = await db.Orders.AsNoTracking().GroupBy(x => x.Stage).Select(group => new { Stage = group.Key, Count = group.Count() }).ToListAsync();

        return Json(new
        {
            months = months.Select(month => month.ToString("MMM yyyy")),
            enquiriesPerMonth = months.Select(month => enquiryDates.Count(date => date.Year == month.Year && date.Month == month.Month)),
            revenuePerMonth = months.Select(month => payments.Where(payment => payment.PaidOn.Year == month.Year && payment.PaidOn.Month == month.Month).Sum(payment => payment.Amount)),
            serviceLabels = byService.Select(x => x.Label),
            serviceCounts = byService.Select(x => x.Count),
            stageLabels = OrderStages.All,
            stageCounts = OrderStages.All.Select(stage => byStage.FirstOrDefault(x => x.Stage == stage)?.Count ?? 0)
        });
    }
}
