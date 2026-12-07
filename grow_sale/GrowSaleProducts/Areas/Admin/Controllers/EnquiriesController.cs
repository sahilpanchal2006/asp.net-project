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
public class EnquiriesController(ApplicationDbContext db, IWebHostEnvironment environment, UserManager<IdentityUser> users, NotificationService notifications, AuditService audit) : Controller
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();
    private static readonly HashSet<string> ValidStatuses = new(StringComparer.Ordinal) { "New", "Contacted", "Quoted", "Completed" };

    public async Task<IActionResult> Index(string? status, string? search, int page = 1)
    {
        const int pageSize = 25;
        var allowedStatuses = new[] { "All", "Open", "New", "Contacted", "Quoted", "Completed" };
        status = string.IsNullOrWhiteSpace(status) ? "All" : status;
        status = allowedStatuses.FirstOrDefault(value => value.Equals(status, StringComparison.OrdinalIgnoreCase)) ?? "All";
        page = Math.Max(1, page);
        ViewBag.CurrentStatus = status;
        ViewBag.SearchTerm = search;

        ViewBag.CountAll = await db.Enquiries.CountAsync();
        ViewBag.CountOpen = await db.Enquiries.CountAsync(e => e.Status == "New" || e.Status == "Contacted");
        ViewBag.CountNew = await db.Enquiries.CountAsync(e => e.Status == "New");
        ViewBag.CountContacted = await db.Enquiries.CountAsync(e => e.Status == "Contacted");
        ViewBag.CountQuoted = await db.Enquiries.CountAsync(e => e.Status == "Quoted");
        ViewBag.CountCompleted = await db.Enquiries.CountAsync(e => e.Status == "Completed");

        var query = db.Enquiries.AsNoTracking().Include(x => x.ServiceItem).AsQueryable();

        if (status.Equals("Open", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(x => x.Status == "New" || x.Status == "Contacted");
        }
        else if (!status.Equals("All", StringComparison.OrdinalIgnoreCase))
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
        if (!ValidStatuses.Contains(enquiry.Status))
            ModelState.AddModelError(nameof(enquiry.Status), "Choose a valid enquiry status.");

        if (!ModelState.IsValid)
        {
            await LoadServices();
            return View(enquiry);
        }

        enquiry.Status = string.IsNullOrWhiteSpace(enquiry.Status) ? "New" : enquiry.Status;
        enquiry.CreatedAt = DateTime.Now;
        db.Enquiries.Add(enquiry);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Enquiry for {enquiry.ClientName} created successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var enquiry = await db.Enquiries.AsNoTracking()
            .Include(x => x.ServiceItem)
            .Include(x => x.AssignedTo)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (enquiry is null) return NotFound();
        ViewBag.Admins = await users.GetUsersInRoleAsync(AppRoles.Admin);
        ViewBag.Quotations = await db.Quotations.AsNoTracking().Where(x => x.EnquiryId == id).OrderByDescending(x => x.Id).ToListAsync();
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

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Status(int id, string status, string? returnStatus, string? returnSearch, int returnPage = 1, bool returnDetails = false)
    {
        var enquiry = await db.Enquiries.FindAsync(id);
        if (enquiry is null) return NotFound();
        if (!ValidStatuses.Contains(status)) return BadRequest();
        enquiry.Status = status;
        await db.SaveChangesAsync();
        TempData["Success"] = $"Status updated to '{status}' for {enquiry.ClientName}.";
        if (returnDetails) return RedirectToAction(nameof(Details), new { id });
        return RedirectToAction(nameof(Index), new { status = returnStatus, search = returnSearch, page = returnPage });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, string? returnStatus, string? returnSearch, int returnPage = 1)
    {
        var enquiry = await db.Enquiries.FindAsync(id);
        if (enquiry is null) return NotFound();

        var clientName = enquiry.ClientName;
        var storedPath = enquiry.DesignFilePath;
        db.Enquiries.Remove(enquiry);
        await db.SaveChangesAsync();
        DeleteDesignFile(storedPath);
        await audit.LogAsync("Deleted enquiry", nameof(Enquiry), id, clientName);

        TempData["Success"] = $"Enquiry from {clientName} was deleted.";
        return RedirectToAction(nameof(Index), new { status = returnStatus, search = returnSearch, page = returnPage });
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
