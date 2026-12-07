using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Customer.Controllers;

[Area("Customer"), Authorize(Roles = AppRoles.Customer)]
public class DashboardController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        // Every query is filtered by the logged-in user, so nobody can see another customer's data.
        var userId = User.UserId();

        ViewBag.Enquiries = await db.Enquiries.AsNoTracking().Include(x => x.ServiceItem)
            .Where(x => x.CustomerUserId == userId).OrderByDescending(x => x.CreatedAt).Take(10).ToListAsync();
        ViewBag.Quotes = await db.Quotations.AsNoTracking().Include(x => x.Items)
            .Where(x => x.CustomerUserId == userId && x.Status == QuoteStatuses.Sent).OrderByDescending(x => x.Id).ToListAsync();
        ViewBag.ActiveOrders = await db.Orders.AsNoTracking()
            .Where(x => x.CustomerUserId == userId && x.Stage != OrderStages.Delivered && x.Stage != OrderStages.Cancelled)
            .OrderByDescending(x => x.Id).ToListAsync();
        ViewBag.ProofOrders = await db.Orders.AsNoTracking()
            .Where(x => x.CustomerUserId == userId && x.Stage == OrderStages.ProofApproval && x.Proofs.Any(proof => proof.Status == ProofStatuses.Pending))
            .ToListAsync();
        ViewBag.PastOrderCount = await db.Orders.CountAsync(x => x.CustomerUserId == userId && (x.Stage == OrderStages.Delivered || x.Stage == OrderStages.Cancelled));

        // Balance is calculated from the payments, so unpaid invoices are picked out after loading.
        var invoices = await db.Invoices.AsNoTracking().Include(x => x.Payments).Include(x => x.Order).Where(x => x.Order!.CustomerUserId == userId).ToListAsync();
        ViewBag.UnpaidInvoices = invoices.Where(x => x.Balance > 0).ToList();

        var designs = await db.CustomerDesigns.AsNoTracking().Where(x => x.CustomerUserId == userId).Select(x => x.Status).ToListAsync();
        ViewBag.DesignCounts = DesignStatuses.All.ToDictionary(status => status, status => designs.Count(x => x == status));

        var profile = await db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        ViewBag.FirstName = profile?.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return View();
    }
}
