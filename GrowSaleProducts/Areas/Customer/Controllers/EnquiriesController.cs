using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Customer.Controllers;

[Area("Customer"), Authorize(Roles = AppRoles.Customer)]
public class EnquiriesController(ApplicationDbContext db, NotificationService notifications, AuditService audit, ExpressPrintingService express) : Controller
{
    public async Task<IActionResult> Details(int id)
    {
        var userId = User.UserId();
        var enquiry = await db.Enquiries.AsNoTracking().Include(x => x.ServiceItem).Include(x => x.CustomerDesign)
            .FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == userId);
        if (enquiry is null) return NotFound();
        ViewBag.Analyses = await db.DesignAnalyses.AsNoTracking().Where(x => x.EnquiryId == id).OrderByDescending(x => x.Id).ToListAsync();
        ViewBag.Quotations = await db.Quotations.AsNoTracking().Include(x => x.Order).Include(x => x.Items).Where(x => x.EnquiryId == id && x.Status != QuoteStatuses.Draft).OrderByDescending(x => x.Id).ToListAsync();
        return View(enquiry);
    }

    // The customer's answer when the admin offers a different completion date.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RespondToDate(int id, bool accept)
    {
        var userId = User.UserId();
        var enquiry = await db.Enquiries.FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == userId);
        if (enquiry is null) return NotFound();
        if (enquiry.ExpressApprovalStatus != ExpressApprovalStatuses.AlternativeSuggested)
        {
            TempData["Error"] = "This date is no longer waiting for your answer.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (accept)
        {
            enquiry.ExpressApprovalStatus = ExpressApprovalStatuses.Approved;
            enquiry.ConfirmedCompletionDate = enquiry.SuggestedCompletionDate;
        }
        else
        {
            enquiry.ExpressApprovalStatus = ExpressApprovalStatuses.Pending;
            enquiry.SuggestedCompletionDate = null;
        }
        await db.SaveChangesAsync();
        if (accept) await express.ApplyToDraftQuotationsAsync(enquiry.Id, enquiry.PriorityType);

        await audit.LogAsync(accept ? "Customer accepted suggested date" : "Customer declined suggested date", nameof(Enquiry), id);
        await notifications.NotifyRoleAsync(AppRoles.Admin, "Urgent request answered",
            $"{enquiry.ClientName} {(accept ? "accepted" : "declined")} the suggested completion date on enquiry #{id}.", $"/Admin/Enquiries/Details/{id}");
        TempData["Success"] = accept ? "Thank you. Your completion date is confirmed." : "Thank you. Our team will review your request again.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
