using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.UI.Services;
using System.Text.Encodings.Web;

namespace GrowSaleProducts.Controllers;

// Only logged-in users can send a query, so every enquiry is tied to an account.
[Authorize]
public class EnquiryController(
    ApplicationDbContext db,
    IConfiguration config,
    IEmailSender emailSender,
    NotificationService notifications,
    ExpressPrintingService express,
    DesignFileStore files,
    ILogger<EnquiryController> logger) : Controller
{
    private const long MaxFileSize = 5 * 1024 * 1024;

    [HttpGet]
    public async Task<IActionResult> Create(int? service, int? quantity, string? repeatOf, int? analysisId, int? designId, string? priority)
    {
        // Logged-in customers should not have to retype their own details.
        var enquiry = new Enquiry { ServiceItemId = service, Quantity = quantity };
        if (PrintPriorities.All.Contains(priority)) enquiry.PriorityType = priority!;
        if (!string.IsNullOrWhiteSpace(repeatOf) && repeatOf.Length <= 40)
            enquiry.Message = $"Please repeat my order {repeatOf}.";
        if (User.IsInRole(AppRoles.Customer))
        {
            var userId = User.UserId();
            var profile = await db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId);
            enquiry.ClientName = profile?.FullName ?? "";
            enquiry.CompanyName = profile?.CompanyName;
            enquiry.Phone = profile?.Phone ?? "";
            enquiry.Email = User.Identity?.Name;
        }

        if (designId.HasValue)
        {
            var design = await MyDesign(designId);
            if (design is null) return NotFound();
            if (!design.IsEditable)
            {
                TempData["Error"] = "This design has already been submitted. Create a new revision to send it again.";
                return RedirectToAction("Index", "Designs", new { area = "Customer" });
            }
            // The print file is made in the browser, so a draft that has none goes back to the editor to make one.
            if (string.IsNullOrEmpty(design.PrintFilePath))
                return Redirect($"{Url.Action("Editor", "DesignStudio", new { id = design.Id })}#submit");
            enquiry.Message ??= $"Please print my design \"{design.DesignName}\" at {design.CanvasWidth:0.##} × {design.CanvasHeight:0.##} {DesignUnits.Label(design.Unit)}.";
            if (analysisId is null)
                analysisId = await db.DesignAnalyses.Where(x => x.CustomerDesignId == design.Id && x.EnquiryId == null).OrderByDescending(x => x.Id).Select(x => (int?)x.Id).FirstOrDefaultAsync();

            // Auto-select category corresponding to the design
            if (!enquiry.ServiceItemId.HasValue || enquiry.ServiceItemId == 0)
            {
                var mockup = design.Category?.MockupType ?? "";
                var catName = design.Category?.Name ?? "";
                var prodType = design.ProductType ?? "";

                var matchedService = await db.ServiceItems.FirstOrDefaultAsync(s =>
                    (mockup == "tshirt" && (s.Title.Contains("Apparel") || s.Title.Contains("T-Shirt") || s.Title.Contains("Garment"))) ||
                    (mockup == "banner" && (s.Title.Contains("Banner") || s.Title.Contains("Flex"))) ||
                    (mockup == "card" && (s.Title.Contains("Visiting") || s.Title.Contains("Business Card"))) ||
                    (mockup == "invitation" && s.Title.Contains("Invitation")) ||
                    (mockup == "mug" && s.Title.Contains("Merchandise")) ||
                    (mockup == "gift" && (s.Title.Contains("Merchandise") || s.Title.Contains("Screen"))) ||
                    (mockup == "box" && s.Title.Contains("Packaging")) ||
                    (mockup == "sticker" && s.Title.Contains("Packaging")) ||
                    (design.Category != null && design.Category.ServiceCategoryId.HasValue && s.CategoryId == design.Category.ServiceCategoryId.Value) ||
                    s.Title.Contains(catName) ||
                    (!string.IsNullOrEmpty(prodType) && s.Title.Contains(prodType)));

                if (matchedService != null)
                {
                    enquiry.ServiceItemId = matchedService.Id;
                }
            }
        }
        if (analysisId.HasValue)
        {
            var analysis = await MyAnalysis(analysisId);
            if (analysis is null) return NotFound();
            enquiry.ServiceItemId ??= analysis.ServiceItemId;
            enquiry.MaterialType ??= analysis.Material;
            if (analysis.Quantity.HasValue && analysis.Quantity > 0) enquiry.Quantity ??= analysis.Quantity;
            enquiry.Message ??= $"Print size: {analysis.PrintWidth:0.##} × {analysis.PrintHeight:0.##} {DesignUnits.Label(analysis.Unit)}.";
        }

        await LoadFormLists(analysisId, designId);
        ViewBag.IsCustomProject = service == 0;
        return View(enquiry);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Enquiry enquiry, int? analysisId, int? designId)
    {
        var isCustomProject = enquiry.ServiceItemId == 0;
        if (isCustomProject)
            enquiry.ServiceItemId = null;

        if (!isCustomProject && !enquiry.ServiceItemId.HasValue)
            ModelState.AddModelError(nameof(enquiry.ServiceItemId), "Please choose what you need printed.");

        if (isCustomProject && string.IsNullOrWhiteSpace(enquiry.Message))
            ModelState.AddModelError(nameof(enquiry.Message), "Please tell us what you would like printed.");

        if (enquiry.ServiceItemId.HasValue &&
            !await db.ServiceItems.AnyAsync(service => service.Id == enquiry.ServiceItemId.Value))
            ModelState.AddModelError(nameof(enquiry.ServiceItemId), "Please choose a valid service or select Other / custom project.");

        // Both are checked against the logged-in user, so nobody can attach someone else's work.
        var design = designId.HasValue ? await MyDesign(designId) : null;
        var analysis = analysisId.HasValue ? await MyAnalysis(analysisId) : null;
        if (designId.HasValue && (design is null || !design.IsEditable || string.IsNullOrEmpty(design.PrintFilePath)))
            ModelState.AddModelError("", "This design can no longer be attached. Please open it again from My Designs.");
        if (analysisId.HasValue && analysis is null)
            ModelState.AddModelError("", "That design check could not be attached. Please run it again.");

        string? referenceFormat = null;
        if (enquiry.ReferenceFile is not null && design is null && analysis is null)
        {
            var (format, error) = await UploadInspector.InspectAsync(enquiry.ReferenceFile, UploadInspector.AllFormats, MaxFileSize);
            if (format is null) ModelState.AddModelError(nameof(enquiry.ReferenceFile), error ?? "Please upload a JPG, PNG, WEBP or PDF file.");
            referenceFormat = format;
        }

        foreach (var (field, message) in await express.ValidateRequestAsync(enquiry))
            ModelState.AddModelError(field, message);

        if (!ModelState.IsValid)
        {
            await LoadFormLists(analysisId, designId);
            ViewBag.IsCustomProject = isCustomProject;
            return View(enquiry);
        }
        enquiry.Status = "New";
        // Set here rather than trusted from the form, which anyone can edit.
        enquiry.CustomerUserId = User.IsInRole(AppRoles.Customer) ? User.UserId() : null;
        enquiry.AssignedToUserId = null;
        enquiry.DesignFilePath = null;

        var isUrgent = PrintPriorities.IsUrgent(enquiry.PriorityType);
        enquiry.ExpressApprovalStatus = isUrgent ? ExpressApprovalStatuses.Pending : ExpressApprovalStatuses.NotRequired;
        if (!isUrgent)
        {
            enquiry.RequestedCompletionDate = null;
            enquiry.PreferredPickupDate = null;
            enquiry.RequiredQuantity = null;
            enquiry.UrgentReason = null;
            enquiry.UrgentInstructions = null;
        }

        var serviceTitle = enquiry.ServiceItemId.HasValue
            ? await db.ServiceItems.Where(service => service.Id == enquiry.ServiceItemId.Value).Select(service => service.Title).FirstOrDefaultAsync()
            : "a custom printing project";

        // The existing attachment pages show DesignFilePath, so a checked or studio design is copied there too.
        if (design is not null)
        {
            enquiry.DesignFilePath = await files.CopyAsync(DesignFileStore.PrintFiles, design.PrintFilePath, DesignFileStore.EnquiryDesigns);
            enquiry.CustomerDesignId = design.Id;
            design.Status = DesignStatuses.Submitted;
            design.UpdatedAt = DateTime.Now;
        }
        else if (analysis is not null)
        {
            enquiry.DesignFilePath = await files.CopyAsync(DesignFileStore.Analyses, analysis.StoredFileName, DesignFileStore.EnquiryDesigns);
        }
        else if (enquiry.ReferenceFile is not null && referenceFormat is not null)
        {
            enquiry.DesignFilePath = await files.SaveAsync(DesignFileStore.EnquiryDesigns, enquiry.ReferenceFile, UploadInspector.ExtensionFor(referenceFormat));
        }

        db.Enquiries.Add(enquiry);
        await db.SaveChangesAsync();

        if (analysis is not null)
        {
            analysis.EnquiryId = enquiry.Id;
            await db.SaveChangesAsync();
        }

        var adminUrl = $"/Admin/Enquiries/Details/{enquiry.Id}";
        await notifications.NotifyRoleAsync(AppRoles.Admin, "New enquiry", $"{enquiry.ClientName} asked about {serviceTitle}.", adminUrl);
        if (isUrgent)
            await notifications.NotifyRoleAsync(AppRoles.Admin, $"URGENT: {enquiry.PriorityType} request",
                $"{enquiry.ClientName} needs {serviceTitle} by {enquiry.RequestedCompletionDate:dd MMM yyyy}. Please approve or reject it.", adminUrl);

        var notificationEmail = config["Business:Email"];
        if (!string.IsNullOrWhiteSpace(notificationEmail))
        {
            try
            {
                string Safe(string? value) => HtmlEncoder.Default.Encode(value ?? "");
                var subject = $"{(isUrgent ? $"URGENT ({enquiry.PriorityType}): " : "")}New website enquiry #{enquiry.Id}";
                var urgentLines = isUrgent
                    ? $"<p><b>Priority:</b> {Safe(enquiry.PriorityType)}</p><p><b>Required by:</b> {enquiry.RequestedCompletionDate:dd MMM yyyy}</p><p><b>Required quantity:</b> {enquiry.RequiredQuantity:N0}</p>"
                    : "";
                var body = $"<h2>New enquiry received</h2><p><b>Enquiry:</b> #{enquiry.Id}</p>{urgentLines}<p><b>Name:</b> {Safe(enquiry.ClientName)}</p><p><b>Email:</b> {Safe(enquiry.Email)}</p><p><b>Phone:</b> {Safe(enquiry.Phone)}</p><p><b>Service:</b> {Safe(serviceTitle)}</p><p><b>Quantity:</b> {(enquiry.Quantity.HasValue ? enquiry.Quantity.Value.ToString("N0") : "Not given")}</p><p><b>Message:</b><br>{Safe(enquiry.Message).Replace("\n", "<br>")}</p>";
                await emailSender.SendEmailAsync(notificationEmail, subject, body);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not email the business about enquiry {EnquiryId}.", enquiry.Id);
            }
        }
        TempData["EnquiryNumber"] = enquiry.Id;
        TempData["EnquiryIsUrgent"] = isUrgent;
        return RedirectToAction(nameof(ThankYou));
    }

    [HttpGet]
    public IActionResult ThankYou() => View();

    private async Task LoadFormLists(int? analysisId, int? designId)
    {
        ViewBag.Services = await db.ServiceItems.AsNoTracking().OrderBy(x => x.Title).ToListAsync();
        ViewBag.ExpressOptions = await express.AvailableAsync();
        ViewBag.AttachedAnalysis = analysisId.HasValue ? await MyAnalysis(analysisId) : null;
        ViewBag.AttachedDesign = designId.HasValue ? await MyDesign(designId) : null;
    }

    private Task<CustomerDesign?> MyDesign(int? id)
    {
        var userId = User.UserId();
        return db.CustomerDesigns.Include(x => x.Category).FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == userId);
    }

    private Task<DesignAnalysis?> MyAnalysis(int? id)
    {
        var userId = User.UserId();
        return db.DesignAnalyses.FirstOrDefaultAsync(x => x.Id == id && x.OwnerUserId == userId);
    }
}
