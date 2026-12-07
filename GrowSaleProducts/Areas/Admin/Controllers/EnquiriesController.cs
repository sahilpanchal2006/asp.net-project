using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.Admin)]
public class EnquiriesController(ApplicationDbContext db, IWebHostEnvironment environment, UserManager<IdentityUser> users, NotificationService notifications, AuditService audit, ExpressPrintingService express) : Controller
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    // "Open" is everything waiting on the business, plus any urgent request still to be decided.
    public async Task<IActionResult> Index(string? status, string? search, int page = 1)
    {
        const int pageSize = 25;
        var allowedStatuses = new[] { "All", "Open", EnquiryStatuses.New, EnquiryStatuses.Contacted, EnquiryStatuses.Quoted, EnquiryStatuses.Accepted, EnquiryStatuses.Rejected, EnquiryStatuses.InOrder, EnquiryStatuses.Completed, EnquiryStatuses.Closed };
        status = string.IsNullOrWhiteSpace(status) ? "All" : status;
        status = allowedStatuses.FirstOrDefault(value => value.Equals(status, StringComparison.OrdinalIgnoreCase)) ?? "All";
        page = Math.Max(1, page);
        ViewBag.CurrentStatus = status;
        ViewBag.SearchTerm = search;

        var counts = await db.Enquiries.GroupBy(e => e.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        ViewBag.Counts = counts;
        ViewBag.CountAll = counts.Values.Sum();
        ViewBag.CountOpen = await db.Enquiries.CountAsync(e => EnquiryStatuses.NeedAction.Contains(e.Status) || e.ExpressApprovalStatus == ExpressApprovalStatuses.Pending);

        var query = db.Enquiries.AsNoTracking().Include(x => x.ServiceItem).AsQueryable();

        if (status == "Open")
        {
            query = query.Where(e => EnquiryStatuses.NeedAction.Contains(e.Status) || e.ExpressApprovalStatus == ExpressApprovalStatuses.Pending);
        }
        else if (status != "All")
        {
            query = query.Where(x => x.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x =>
                x.ClientName.ToLower().Contains(term) ||
                (x.CompanyName != null && x.CompanyName.ToLower().Contains(term)) ||
                x.Phone.Contains(term) ||
                (x.Email != null && x.Email.ToLower().Contains(term)) ||
                (x.MaterialType != null && x.MaterialType.ToLower().Contains(term)) ||
                (x.Message != null && x.Message.ToLower().Contains(term)));
        }

        var totalResults = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalResults / (double)pageSize));
        page = Math.Min(page, totalPages);
        ViewBag.Page = page;
        ViewBag.TotalPages = totalPages;
        ViewBag.TotalResults = totalResults;

        var list = await query.OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return View(list);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await LoadServices();
        return View(new Enquiry());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Enquiry enquiry)
    {
        if (enquiry.ServiceItemId == 0) enquiry.ServiceItemId = null;
        if (enquiry.ServiceItemId.HasValue && !await db.ServiceItems.AnyAsync(service => service.Id == enquiry.ServiceItemId.Value))
            ModelState.AddModelError(nameof(enquiry.ServiceItemId), "Choose a valid service.");

        if (!ModelState.IsValid)
        {
            await LoadServices();
            return View(enquiry);
        }

        // Set here rather than trusted from the form. A matching customer account means
        // they can follow the enquiry and answer its quotation in their portal.
        var customer = string.IsNullOrWhiteSpace(enquiry.Email) ? null : await users.FindByEmailAsync(enquiry.Email);
        enquiry.CustomerUserId = customer is not null && await users.IsInRoleAsync(customer, AppRoles.Customer) ? customer.Id : null;
        enquiry.AssignedToUserId = null;
        enquiry.DesignFilePath = null;
        enquiry.Status = EnquiryStatuses.New;
        enquiry.PriorityType = PrintPriorities.Standard;
        enquiry.CreatedAt = DateTime.Now;
        db.Enquiries.Add(enquiry);
        await db.SaveChangesAsync();
        await audit.LogAsync("Created enquiry", nameof(Enquiry), enquiry.Id, enquiry.ClientName);
        TempData["Success"] = enquiry.CustomerUserId is null
            ? $"Enquiry for {enquiry.ClientName} saved."
            : $"Enquiry for {enquiry.ClientName} saved and linked to their customer account.";
        return RedirectToAction(nameof(Details), new { id = enquiry.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var enquiry = await db.Enquiries.AsNoTracking()
            .Include(x => x.ServiceItem)
            .Include(x => x.AssignedTo)
            .Include(x => x.CustomerDesign)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (enquiry is null) return NotFound();
        ViewBag.Admins = await users.GetUsersInRoleAsync(AppRoles.Admin);
        ViewBag.Analyses = await db.DesignAnalyses.AsNoTracking().Where(x => x.EnquiryId == id).OrderByDescending(x => x.Id).ToListAsync();
        ViewBag.Quotations = await db.Quotations.AsNoTracking().Include(x => x.Order).Include(x => x.Items).Where(x => x.EnquiryId == id).OrderByDescending(x => x.Id).ToListAsync();
        return View(enquiry);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(int id, string? assignedToUserId)
    {
        var enquiry = await db.Enquiries.FindAsync(id);
        if (enquiry is null) return NotFound();
        assignedToUserId = string.IsNullOrEmpty(assignedToUserId) ? null : assignedToUserId;
        if (assignedToUserId is not null && (await users.GetUsersInRoleAsync(AppRoles.Admin)).All(user => user.Id != assignedToUserId)) return BadRequest();

        enquiry.AssignedToUserId = assignedToUserId;
        await db.SaveChangesAsync();
        await notifications.NotifyAsync(assignedToUserId, "Enquiry assigned", $"Please follow up the enquiry from {enquiry.ClientName}.", $"/Admin/Enquiries/Details/{id}");
        await audit.LogAsync("Assigned enquiry", nameof(Enquiry), id);
        TempData["Success"] = "Assignment saved.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ExpressDecision(int id, ExpressDecisionForm form)
    {
        var enquiry = await db.Enquiries.FindAsync(id);
        if (enquiry is null) return NotFound();
        if (enquiry.ExpressApprovalStatus == ExpressApprovalStatuses.NotRequired) return BadRequest();

        enquiry.ExpressAdminNotes = string.IsNullOrWhiteSpace(form.InternalNotes) ? null : form.InternalNotes.Trim();
        if (form.Decision == "notes")
        {
            await db.SaveChangesAsync();
            TempData["Success"] = "Internal notes saved.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (enquiry.ExpressApprovalStatus is not (ExpressApprovalStatuses.Pending or ExpressApprovalStatuses.AlternativeSuggested))
        {
            TempData["Error"] = "This urgent request has already been decided.";
            return RedirectToAction(nameof(Details), new { id });
        }

        string customerMessage;
        switch (form.Decision)
        {
            case "approve":
                var confirmed = form.ConfirmedCompletionDate ?? enquiry.RequestedCompletionDate;
                if (confirmed is null || confirmed.Value.Date < DateTime.Today)
                {
                    TempData["Error"] = "Choose a completion date from today onwards before approving.";
                    return RedirectToAction(nameof(Details), new { id });
                }
                enquiry.ExpressApprovalStatus = ExpressApprovalStatuses.Approved;
                enquiry.ConfirmedCompletionDate = confirmed;
                enquiry.SuggestedCompletionDate = null;
                customerMessage = $"Your {enquiry.PriorityType} request #{id} is approved. Confirmed completion: {confirmed:dd MMM yyyy}.";
                break;
            case "reject":
                if (string.IsNullOrWhiteSpace(form.RejectionReason))
                {
                    TempData["Error"] = "Please give a reason for rejecting this urgent request.";
                    return RedirectToAction(nameof(Details), new { id });
                }
                enquiry.ExpressApprovalStatus = ExpressApprovalStatuses.Rejected;
                enquiry.ExpressRejectionReason = form.RejectionReason.Trim();
                enquiry.SuggestedCompletionDate = null;
                enquiry.ConfirmedCompletionDate = null;
                customerMessage = $"We cannot take urgent request #{id}. Reason: {enquiry.ExpressRejectionReason}";
                break;
            case "suggest":
                if (form.SuggestedCompletionDate is null || form.SuggestedCompletionDate.Value.Date < DateTime.Today)
                {
                    TempData["Error"] = "Choose a date from today onwards to suggest.";
                    return RedirectToAction(nameof(Details), new { id });
                }
                enquiry.ExpressApprovalStatus = ExpressApprovalStatuses.AlternativeSuggested;
                enquiry.SuggestedCompletionDate = form.SuggestedCompletionDate;
                customerMessage = $"We suggest {form.SuggestedCompletionDate:dd MMM yyyy} for urgent request #{id}. Please tell us if this works for you.";
                break;
            case "convert":
                enquiry.ExpressApprovalStatus = ExpressApprovalStatuses.ConvertedToStandard;
                enquiry.PriorityType = PrintPriorities.Standard;
                enquiry.SuggestedCompletionDate = null;
                enquiry.ConfirmedCompletionDate = null;
                customerMessage = $"Request #{id} was moved to our normal production schedule. No urgent charge applies.";
                break;
            default:
                return BadRequest();
        }

        enquiry.ExpressDecidedBy = User.Identity?.Name;
        enquiry.ExpressDecidedAt = DateTime.Now;
        await db.SaveChangesAsync();

        // Only drafts follow the decision: a quotation already sent to the customer stays as sent.
        var quotePriority = enquiry.ExpressApprovalStatus == ExpressApprovalStatuses.Approved ? enquiry.PriorityType : PrintPriorities.Standard;
        await express.ApplyToDraftQuotationsAsync(id, quotePriority);

        await audit.LogAsync("Decided urgent request", nameof(Enquiry), id, enquiry.ExpressApprovalStatus);
        await notifications.NotifyAsync(enquiry.CustomerUserId, "Urgent request update", customerMessage, $"/Customer/Enquiries/Details/{id}");
        TempData["Success"] = $"Urgent request marked: {enquiry.ExpressApprovalStatus}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> ViewDesign(int id)
    {
        var storedPath = await db.Enquiries.AsNoTracking()
            .Where(enquiry => enquiry.Id == id)
            .Select(enquiry => enquiry.DesignFilePath)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(storedPath)) return NotFound();

        var fileName = Path.GetFileName(storedPath);
        if (string.IsNullOrWhiteSpace(fileName)) return NotFound();
        var privatePath = Path.Combine(environment.ContentRootPath, "uploads", "designs", fileName);
        var legacyPath = Path.Combine(environment.WebRootPath, "uploads", "designs", fileName);
        var fullPath = System.IO.File.Exists(privatePath) ? privatePath : legacyPath;
        if (!System.IO.File.Exists(fullPath)) return NotFound();

        ContentTypes.TryGetContentType(fileName, out var contentType);
        var mimeType = contentType ?? "application/octet-stream";
        Response.Headers["Content-Disposition"] = $"inline; filename=\"{fileName}\"";
        return PhysicalFile(fullPath, mimeType, enableRangeProcessing: true);
    }

    [HttpGet]
    public async Task<IActionResult> DownloadDesign(int id)
    {
        var storedPath = await db.Enquiries.AsNoTracking()
            .Where(enquiry => enquiry.Id == id)
            .Select(enquiry => enquiry.DesignFilePath)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(storedPath)) return NotFound();

        var fileName = Path.GetFileName(storedPath);
        if (string.IsNullOrWhiteSpace(fileName)) return NotFound();
        var privatePath = Path.Combine(environment.ContentRootPath, "uploads", "designs", fileName);
        var legacyPath = Path.Combine(environment.WebRootPath, "uploads", "designs", fileName);
        var fullPath = System.IO.File.Exists(privatePath) ? privatePath : legacyPath;
        if (!System.IO.File.Exists(fullPath)) return NotFound();

        ContentTypes.TryGetContentType(fileName, out var contentType);
        return PhysicalFile(fullPath, contentType ?? "application/octet-stream", fileName, enableRangeProcessing: true);
    }

    // The only two statuses set by hand. Both are one-way: neither can be undone.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkContacted(int id)
    {
        var enquiry = await db.Enquiries.FindAsync(id);
        if (enquiry is null) return NotFound();
        if (enquiry.Status != EnquiryStatuses.New)
        {
            TempData["Error"] = "Only a new enquiry can be marked as contacted.";
            return RedirectToAction(nameof(Details), new { id });
        }

        enquiry.Status = EnquiryStatuses.Contacted;
        await db.SaveChangesAsync();
        await audit.LogAsync("Marked enquiry contacted", nameof(Enquiry), id);
        TempData["Success"] = $"{enquiry.ClientName} marked as contacted.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(int id)
    {
        var enquiry = await db.Enquiries.FindAsync(id);
        if (enquiry is null) return NotFound();
        var quotations = await db.Quotations.AsNoTracking().Where(x => x.EnquiryId == id && x.Status == QuoteStatuses.Sent).ToListAsync();
        var quoteRanOut = enquiry.Status == EnquiryStatuses.Quoted && quotations.All(x => x.IsExpired);
        if (!EnquiryStatuses.CanClose(enquiry.Status) && !quoteRanOut)
        {
            TempData["Error"] = "This enquiry has a quotation or order in progress, so it cannot be closed.";
            return RedirectToAction(nameof(Details), new { id });
        }

        enquiry.Status = EnquiryStatuses.Closed;
        await db.SaveChangesAsync();
        await audit.LogAsync("Closed enquiry", nameof(Enquiry), id, enquiry.ClientName);
        await notifications.NotifyAsync(enquiry.CustomerUserId, "Request closed", $"Your request #{id} has been closed. Please send a new request if you still need this.", $"/Customer/Enquiries/Details/{id}");
        TempData["Success"] = "Enquiry closed.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var enquiry = await db.Enquiries.FindAsync(id);
        if (enquiry is null) return NotFound();
        // A quotation or order must keep its link to the request it came from.
        if (await db.Quotations.AnyAsync(x => x.EnquiryId == id))
        {
            TempData["Error"] = "This enquiry has a quotation, so it is kept for your records. Close it instead.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var clientName = enquiry.ClientName;
        var storedPath = enquiry.DesignFilePath;
        db.Enquiries.Remove(enquiry);
        await db.SaveChangesAsync();
        DeleteDesignFile(storedPath);
        await audit.LogAsync("Deleted enquiry", nameof(Enquiry), id, clientName);

        TempData["Success"] = $"Enquiry from {clientName} was deleted.";
        return RedirectToAction(nameof(Index));
    }

    private void DeleteDesignFile(string? storedPath)
    {
        var fileName = Path.GetFileName(storedPath);
        if (string.IsNullOrWhiteSpace(fileName)) return;

        var privatePath = Path.Combine(environment.ContentRootPath, "uploads", "designs", fileName);
        var legacyPath = Path.Combine(environment.WebRootPath, "uploads", "designs", fileName);
        var fullPath = System.IO.File.Exists(privatePath) ? privatePath : legacyPath;
        try
        {
            if (System.IO.File.Exists(fullPath)) System.IO.File.Delete(fullPath);
        }
        catch (IOException)
        {
            // The enquiry has already been deleted; a locked attachment should not turn that into a failed response.
        }
        catch (UnauthorizedAccessException)
        {
            // The enquiry has already been deleted; attachment cleanup can be retried by the host if needed.
        }
    }

    private async Task LoadServices()
    {
        ViewBag.Services = await db.ServiceItems.AsNoTracking().OrderBy(x => x.Title).ToListAsync();
    }
}
