using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.Admin)]
public class QuotationsController(
    ApplicationDbContext db,
    UserManager<IdentityUser> users,
    OrderWorkflowService workflow,
    NotificationService notifications,
    AuditService audit) : Controller
{
    public async Task<IActionResult> Index(string? status, string? search, int page = 1)
    {
        const int pageSize = 15;
        var query = db.Quotations.AsNoTracking().Include(x => x.Items).Include(x => x.Order).AsQueryable();
        if (QuoteStatuses.All.Contains(status)) query = query.Where(x => x.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x => x.QuoteNumber.ToLower().Contains(term) || x.ClientName.ToLower().Contains(term) || x.ClientPhone.Contains(term));
        }

        var total = await query.CountAsync();
        ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Clamp(page, 1, (int)ViewBag.TotalPages);
        ViewBag.Page = page;
        ViewBag.Status = status;
        ViewBag.Search = search;
        return View(await query.OrderByDescending(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? enquiryId)
    {
        var form = new QuotationForm();
        if (enquiryId.HasValue)
        {
            var enquiry = await db.Enquiries.AsNoTracking().Include(x => x.ServiceItem).FirstOrDefaultAsync(x => x.Id == enquiryId);
            if (enquiry is null) return NotFound();
            form.EnquiryId = enquiry.Id;
            form.CustomerUserId = enquiry.CustomerUserId;
            form.ClientName = enquiry.ClientName;
            form.CompanyName = enquiry.CompanyName;
            form.ClientPhone = enquiry.Phone;
            form.ClientEmail = enquiry.Email;
            form.Items.Add(new QuotationItemForm
            {
                ServiceItemId = enquiry.ServiceItemId,
                Description = enquiry.ServiceItem?.Title ?? "Custom printing project",
                Quantity = enquiry.Quantity ?? 1
            });
        }
        else
        {
            form.Items.Add(new QuotationItemForm());
        }
        await LoadFormLists();
        return View("Form", form);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(QuotationForm form)
    {
        await ValidateForm(form);
        if (!ModelState.IsValid)
        {
            await LoadFormLists();
            return View("Form", form);
        }

        var quotation = new Quotation
        {
            // A unique placeholder, because the real number uses the database Id.
            QuoteNumber = Guid.NewGuid().ToString("N"),
            EnquiryId = form.EnquiryId,
            CreatedBy = User.Identity?.Name
        };
        CopyForm(form, quotation);
        db.Quotations.Add(quotation);
        await db.SaveChangesAsync();
        quotation.QuoteNumber = $"QUO-{quotation.CreatedAt:yyyy}-{quotation.Id:D4}";
        await db.SaveChangesAsync();

        await audit.LogAsync("Created quotation", nameof(Quotation), quotation.QuoteNumber, quotation.ClientName);
        TempData["Success"] = $"Quotation {quotation.QuoteNumber} saved as a draft.";
        return RedirectToAction(nameof(Details), new { id = quotation.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var quotation = await db.Quotations.AsNoTracking().Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id);
        if (quotation is null) return NotFound();
        if (quotation.Status != QuoteStatuses.Draft)
        {
            TempData["Error"] = "Only a draft quotation can be edited. A sent quotation is a promise to the customer.";
            return RedirectToAction(nameof(Details), new { id });
        }

        await LoadFormLists();
        return View("Form", new QuotationForm
        {
            Id = quotation.Id,
            EnquiryId = quotation.EnquiryId,
            CustomerUserId = quotation.CustomerUserId,
            ClientName = quotation.ClientName,
            CompanyName = quotation.CompanyName,
            ClientPhone = quotation.ClientPhone,
            ClientEmail = quotation.ClientEmail,
            GstPercent = quotation.GstPercent,
            DiscountAmount = quotation.DiscountAmount,
            ValidUntil = quotation.ValidUntil,
            Notes = quotation.Notes,
            Items = quotation.Items.Select(item => new QuotationItemForm
            {
                ServiceItemId = item.ServiceItemId,
                Description = item.Description,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice
            }).ToList()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, QuotationForm form)
    {
        var quotation = await db.Quotations.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id);
        if (quotation is null) return NotFound();
        if (quotation.Status != QuoteStatuses.Draft) return BadRequest();

        form.Id = id;
        await ValidateForm(form);
        if (!ModelState.IsValid)
        {
            await LoadFormLists();
            return View("Form", form);
        }

        db.QuotationItems.RemoveRange(quotation.Items);
        quotation.Items.Clear();
        CopyForm(form, quotation);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Quotation {quotation.QuoteNumber} updated.";
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var quotation = await LoadQuotation(id);
        return quotation is null ? NotFound() : View(quotation);
    }

    public async Task<IActionResult> Print(int id)
    {
        var quotation = await LoadQuotation(id);
        return quotation is null ? NotFound() : View("~/Views/Shared/QuotePrint.cshtml", quotation);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(int id)
    {
        var quotation = await db.Quotations.Include(x => x.Enquiry).FirstOrDefaultAsync(x => x.Id == id);
        if (quotation is null) return NotFound();
        if (quotation.Status != QuoteStatuses.Draft) return BadRequest();

        quotation.Status = QuoteStatuses.Sent;
        if (quotation.Enquiry is not null) quotation.Enquiry.Status = "Quoted";
        await db.SaveChangesAsync();

        await audit.LogAsync("Sent quotation", nameof(Quotation), quotation.QuoteNumber);
        await notifications.NotifyAsync(quotation.CustomerUserId, "New quotation", $"Quotation {quotation.QuoteNumber} is ready for your review.", $"/Customer/Quotes/Details/{quotation.Id}");
        TempData["Success"] = quotation.CustomerUserId is null
            ? "Marked as sent. This client has no login, so share the printed copy and record their answer here."
            : "Quotation sent to the customer's portal.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // For clients who answer by phone or in person rather than through the portal.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordResponse(int id, bool accepted)
    {
        var quotation = await db.Quotations.FindAsync(id);
        if (quotation is null) return NotFound();
        if (quotation.Status != QuoteStatuses.Sent) return BadRequest();

        quotation.Status = accepted ? QuoteStatuses.Accepted : QuoteStatuses.Rejected;
        quotation.CustomerResponse = "Recorded by staff";
        await db.SaveChangesAsync();
        await audit.LogAsync(accepted ? "Recorded acceptance" : "Recorded rejection", nameof(Quotation), quotation.QuoteNumber);
        TempData["Success"] = $"Quotation marked as {quotation.Status}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConvertToOrder(int id)
    {
        var quotation = await db.Quotations.Include(x => x.Items).Include(x => x.Order).FirstOrDefaultAsync(x => x.Id == id);
        if (quotation is null) return NotFound();
        if (quotation.Status != QuoteStatuses.Accepted || quotation.Order is not null)
        {
            TempData["Error"] = "Only an accepted quotation without an order can be converted.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var order = await workflow.CreateFromQuotationAsync(quotation, User.Identity?.Name ?? "Staff");
        TempData["Success"] = $"Order {order.OrderNumber} created. Assign a designer and production staff next.";
        return RedirectToAction("Details", "Orders", new { id = order.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var quotation = await db.Quotations.FindAsync(id);
        if (quotation is null) return NotFound();
        if (quotation.Status != QuoteStatuses.Draft)
        {
            TempData["Error"] = "Only drafts can be deleted, so the record of what was sent to customers stays complete.";
            return RedirectToAction(nameof(Details), new { id });
        }
        db.Quotations.Remove(quotation);
        await db.SaveChangesAsync();
        await audit.LogAsync("Deleted draft quotation", nameof(Quotation), quotation.QuoteNumber);
        TempData["Success"] = "Draft quotation deleted.";
        return RedirectToAction(nameof(Index));
    }

    private Task<Quotation?> LoadQuotation(int id) => db.Quotations.AsNoTracking()
        .Include(x => x.Items)
        .Include(x => x.Order)
        .Include(x => x.Enquiry)
        .FirstOrDefaultAsync(x => x.Id == id);

    private async Task ValidateForm(QuotationForm form)
    {
        form.Items = form.Items.Where(item => !string.IsNullOrWhiteSpace(item.Description) || item.UnitPrice > 0).ToList();
        if (form.Items.Count == 0) ModelState.AddModelError("", "Add at least one line item.");

        // A service can be deleted while this form is open, so check each one still exists.
        var serviceIds = form.Items.Where(item => item.ServiceItemId.HasValue).Select(item => item.ServiceItemId!.Value).Distinct().ToList();
        var validServiceIds = await db.ServiceItems.Where(service => serviceIds.Contains(service.Id)).Select(service => service.Id).ToListAsync();
        if (serviceIds.Except(validServiceIds).Any()) ModelState.AddModelError("", "One of the chosen services no longer exists. Please choose again.");

        if (form.ValidUntil.Date < DateTime.Today) ModelState.AddModelError(nameof(form.ValidUntil), "Choose today or a later date.");
        if (form.DiscountAmount > form.Items.Sum(item => item.Quantity * item.UnitPrice)) ModelState.AddModelError(nameof(form.DiscountAmount), "The discount cannot be more than the subtotal.");

        if (!string.IsNullOrEmpty(form.CustomerUserId))
        {
            var customer = await users.FindByIdAsync(form.CustomerUserId);
            if (customer is null || !await users.IsInRoleAsync(customer, AppRoles.Customer))
                ModelState.AddModelError(nameof(form.CustomerUserId), "Choose a valid customer.");
        }
    }

    private static void CopyForm(QuotationForm form, Quotation quotation)
    {
        quotation.CustomerUserId = string.IsNullOrEmpty(form.CustomerUserId) ? null : form.CustomerUserId;
        quotation.ClientName = form.ClientName;
        quotation.CompanyName = form.CompanyName;
        quotation.ClientPhone = form.ClientPhone;
        quotation.ClientEmail = form.ClientEmail;
        quotation.GstPercent = form.GstPercent;
        quotation.DiscountAmount = form.DiscountAmount;
        quotation.ValidUntil = form.ValidUntil;
        quotation.Notes = form.Notes;
        quotation.Items.AddRange(form.Items.Select(item => new QuotationItem
        {
            ServiceItemId = item.ServiceItemId,
            Description = item.Description,
            Quantity = item.Quantity,
            UnitPrice = item.UnitPrice
        }));
    }

    private async Task LoadFormLists()
    {
        ViewBag.Services = await db.ServiceItems.AsNoTracking().OrderBy(x => x.Title).ToListAsync();
        var customers = await users.GetUsersInRoleAsync(AppRoles.Customer);
        ViewBag.Customers = customers.OrderBy(x => x.Email).ToList();
    }
}
