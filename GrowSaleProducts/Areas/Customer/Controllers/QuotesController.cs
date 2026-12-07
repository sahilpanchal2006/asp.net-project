using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Customer.Controllers;

[Area("Customer"), Authorize(Roles = AppRoles.Customer)]
public class QuotesController(ApplicationDbContext db, OrderWorkflowService workflow, NotificationService notifications, AuditService audit) : Controller
{
    public async Task<IActionResult> Index()
    {
        var userId = User.UserId();
        // A draft is still being worked on by staff, so the customer does not see it.
        return View(await db.Quotations.AsNoTracking().Include(x => x.Items)
            .Where(x => x.CustomerUserId == userId && x.Status != QuoteStatuses.Draft)
            .OrderByDescending(x => x.Id).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var quotation = await MyQuotation(id);
        return quotation is null ? NotFound() : View(quotation);
    }

    public async Task<IActionResult> Print(int id)
    {
        var quotation = await MyQuotation(id);
        return quotation is null ? NotFound() : View("~/Views/Shared/QuotePrint.cshtml", quotation);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Respond(int id, bool accept, string? comment)
    {
        var userId = User.UserId();
        var quotation = await db.Quotations.Include(x => x.Items).Include(x => x.Order).FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == userId);
        if (quotation is null) return NotFound();

        if (quotation.Status != QuoteStatuses.Sent || quotation.IsExpired)
        {
            TempData["Error"] = "This quotation can no longer be answered. Please contact us for a new one.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var response = comment is { Length: > 500 } ? comment[..500] : comment;
        if (accept)
        {
            await workflow.AcceptQuotationAsync(quotation, response);
            await audit.LogAsync("Customer accepted quotation", nameof(Quotation), quotation.QuoteNumber);
            TempData["Success"] = "Thank you for accepting. We are confirming your order now.";
            return RedirectToAction(nameof(Details), new { id });
        }

        quotation.Status = QuoteStatuses.Rejected;
        quotation.CustomerResponse = response;
        await db.SaveChangesAsync();
        await workflow.SyncEnquiryStatusAsync(quotation.EnquiryId);

        await audit.LogAsync("Customer rejected quotation", nameof(Quotation), quotation.QuoteNumber);
        await notifications.NotifyRoleAsync(AppRoles.Admin, "Quotation answered", $"{quotation.ClientName} rejected quotation {quotation.QuoteNumber}.", $"/Admin/Quotations/Details/{id}");

        TempData["Success"] = "Your answer has been sent to our team.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private Task<Quotation?> MyQuotation(int id)
    {
        var userId = User.UserId();
        return db.Quotations.AsNoTracking().Include(x => x.Items).Include(x => x.Order)
            .FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == userId && x.Status != QuoteStatuses.Draft);
    }
}
