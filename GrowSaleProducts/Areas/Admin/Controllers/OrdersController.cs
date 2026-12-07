using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.AllStaff)]
public class OrdersController(
    ApplicationDbContext db,
    UserManager<IdentityUser> users,
    OrderWorkflowService workflow,
    NotificationService notifications,
    AuditService audit,
    OnlinePaymentService onlinePayments) : Controller
{
    public async Task<IActionResult> Index(string? stage, string? search, string? sort, int page = 1)
    {
        const int pageSize = 15;
        var query = VisibleOrders().AsNoTracking().AsQueryable();

        if (OrderStages.All.Contains(stage)) query = query.Where(x => x.Stage == stage);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.OrderNumber.Contains(term) || x.Title.Contains(term)
                || x.ClientName.Contains(term) || x.ClientPhone.Contains(term) || (x.ClientEmail != null && x.ClientEmail.Contains(term)));
        }

        var total = await query.CountAsync();
        ViewBag.TotalOrders = total;
        ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Clamp(page, 1, (int)ViewBag.TotalPages);
        ViewBag.Page = page;
        ViewBag.Stage = stage;
        ViewBag.Search = search;
        ViewBag.Sort = sort == "newest" ? "newest" : "priority";
        var ordered = sort == "newest" ? query.OrderByDescending(x => x.Id) : ByPriority(query);
        return View(await ordered.Include(x => x.Designer).Include(x => x.ProductionStaff)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }

    // Everything still open, most urgent first and then by the nearest deadline.
    public async Task<IActionResult> Schedule()
    {
        var jobs = await ByPriority(VisibleOrders().AsNoTracking().Where(x => x.Stage != OrderStages.Delivered && x.Stage != OrderStages.Cancelled))
            .Include(x => x.Designer).Include(x => x.ProductionStaff).ToListAsync();
        return View(jobs);
    }

    private static IOrderedQueryable<Order> ByPriority(IQueryable<Order> query) => query
        .OrderBy(x => x.Stage == OrderStages.Delivered || x.Stage == OrderStages.Cancelled ? 1 : 0)
        .ThenBy(x => x.Priority == OrderPriorities.SuperExpress ? 0 : x.Priority == OrderPriorities.Express ? 1 : 2)
        .ThenBy(x => (x.ConfirmedCompletionDate ?? x.RequestedCompletionDate ?? x.DueDate) == null ? 1 : 0)
        .ThenBy(x => x.ConfirmedCompletionDate ?? x.RequestedCompletionDate ?? x.DueDate)
        .ThenByDescending(x => x.Id);

    public async Task<IActionResult> Details(int id)
    {
        await onlinePayments.SyncOrderAsync(id);
        var order = await db.Orders.AsNoTracking().Include(x => x.History).Include(x => x.Proofs).Include(x => x.Messages)
            .Include(x => x.MaterialsUsed).ThenInclude(x => x.Material)
            .Include(x => x.Designer).Include(x => x.ProductionStaff).Include(x => x.Quotation)
            .Include(x => x.Invoice).ThenInclude(x => x!.Payments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (order is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, order)) return Forbid();

        ViewBag.AllowedStages = OrderWorkflowService.AllowedStages(User, order);
        if (User.IsInRole(AppRoles.Admin))
        {
            var dpUsers = await users.GetUsersInRoleAsync(AppRoles.DesignAndProduction);
            var designers = await users.GetUsersInRoleAsync(AppRoles.Designer);
            var prod = await users.GetUsersInRoleAsync(AppRoles.ProductionStaff);
            var allStaff = dpUsers.Concat(designers).Concat(prod).GroupBy(u => u.Id).Select(g => g.First()).ToList();
            ViewBag.StaffMembers = allStaff;
            ViewBag.Designers = allStaff;
            ViewBag.ProductionStaff = allStaff;
        }
        if (User.IsInRole(AppRoles.Admin) || User.IsDesignAndProduction())
            ViewBag.Materials = await db.Materials.AsNoTracking().OrderBy(x => x.Name).ToListAsync();

        // What the customer sent: the staff member has already been checked against this job above.
        if (order.Quotation?.EnquiryId is { } enquiryId)
        {
            var enquiry = await db.Enquiries.AsNoTracking().Include(x => x.CustomerDesign).FirstOrDefaultAsync(x => x.Id == enquiryId);
            ViewBag.Design = enquiry?.CustomerDesign;
            ViewBag.Enquiry = enquiry;
            if (User.IsInRole(AppRoles.Admin) || User.IsDesignAndProduction())
            {
                var designId = enquiry?.CustomerDesignId;
                ViewBag.Analyses = await db.DesignAnalyses.AsNoTracking()
                    .Where(x => x.EnquiryId == enquiryId || (designId != null && x.CustomerDesignId == designId))
                    .OrderByDescending(x => x.Id).ToListAsync();
            }
        }
        return View(order);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Assign(int id, string? staffId, string? designerId, string? productionStaffId, DateTime? dueDate, string priority, DateTime? confirmedCompletionDate)
    {
        var order = await db.Orders.FindAsync(id);
        if (order is null) return NotFound();

        var effectiveStaffId = !string.IsNullOrWhiteSpace(staffId) ? staffId : (!string.IsNullOrWhiteSpace(designerId) ? designerId : productionStaffId);
        effectiveStaffId = string.IsNullOrWhiteSpace(effectiveStaffId) ? null : effectiveStaffId;
        if (effectiveStaffId != null && !await HasStaffRole(effectiveStaffId)) return BadRequest();
        var staffChanged = effectiveStaffId != (order.DesignerId ?? order.ProductionStaffId);
        order.DesignerId = effectiveStaffId;
        order.ProductionStaffId = effectiveStaffId;








        order.DueDate = dueDate;

        // The admin can override priority. It changes the queue only: the price was agreed on the quotation.
        var newPriority = OrderPriorities.All.Contains(priority) ? priority : order.Priority;
        var priorityChanged = newPriority != order.Priority;
        if (priorityChanged)
            db.OrderStageHistories.Add(new OrderStageHistory { OrderId = order.Id, Stage = order.Stage, Note = $"Priority changed from {order.Priority} to {newPriority}", ChangedBy = User.Identity?.Name });
        order.Priority = newPriority;

        var dateChanged = confirmedCompletionDate?.Date != order.ConfirmedCompletionDate?.Date;
        var previousDate = order.ConfirmedCompletionDate;
        if (dateChanged)
        {
            order.PreviousCompletionDate = previousDate;
            order.ConfirmedCompletionDate = confirmedCompletionDate;
            order.CompletionDateChangedAt = DateTime.Now;
            var note = previousDate.HasValue
                ? $"Completion date changed from {previousDate:dd MMM yyyy} to {confirmedCompletionDate:dd MMM yyyy}"
                : $"Completion date set to {confirmedCompletionDate:dd MMM yyyy}";
            db.OrderStageHistories.Add(new OrderStageHistory { OrderId = order.Id, Stage = order.Stage, Note = note, ChangedBy = User.Identity?.Name });
        }
        await db.SaveChangesAsync();

        if (priorityChanged && order.ProductionStaffId is not null)
            await notifications.NotifyAsync(order.ProductionStaffId, "Job priority changed", $"Order {order.OrderNumber} is now {newPriority}.", $"/Admin/Orders/Details/{order.Id}");

        if (dateChanged)
        {
            var dateMessage = previousDate.HasValue
                ? $"The completion date for order {order.OrderNumber} has changed to {confirmedCompletionDate:dd MMM yyyy}."
                : $"The completion date for order {order.OrderNumber} has been set to {confirmedCompletionDate:dd MMM yyyy}.";
            await notifications.NotifyAsync(order.CustomerUserId, "Completion date updated", dateMessage, $"/Customer/Orders/Details/{order.Id}");
            if (order.ProductionStaffId is not null)
                await notifications.NotifyAsync(order.ProductionStaffId, "Completion date changed", $"Order {order.OrderNumber}: new completion date {confirmedCompletionDate:dd MMM yyyy}.", $"/Admin/Orders/Details/{order.Id}");
        }

        var url = $"/Admin/Orders/Details/{order.Id}";
        if (staffChanged && effectiveStaffId != null) await notifications.NotifyAsync(effectiveStaffId, "New job assignment", $"You were assigned order {order.OrderNumber}: {order.Title}.", url);

        await audit.LogAsync("Assigned order", nameof(Order), order.OrderNumber);
        TempData["Success"] = "Assignment saved.";

        // Assigning someone starts the job, because Design & Production take over from In Design.
        if (effectiveStaffId != null && order.Stage == OrderStages.Confirmed)
        {
            await workflow.ChangeStageAsync(order, OrderStages.InDesign, "Design started when the job was assigned", User.Identity?.Name ?? "Admin");
            TempData["Success"] = "Assignment saved and the job moved to In Design.";
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeStage(int id, string stage, string? note)
    {
        var order = await db.Orders.Include(x => x.Proofs).FirstOrDefaultAsync(x => x.Id == id);
        if (order is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, order)) return Forbid();
        // Checked on the server too: hiding an option in the page is not security.
        if (!OrderWorkflowService.AllowedStages(User, order).Contains(stage))
        {
            // Usually a page left open while the job moved on, such as the customer answering a proof.
            TempData["Error"] = $"This job cannot move to {stage} from {order.Stage}. The page now shows its current step.";
            return RedirectToAction(nameof(Details), new { id });
        }

        await workflow.ChangeStageAsync(order, stage, note, User.Identity?.Name ?? "Staff");
        TempData["Success"] = $"Order moved to {stage}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.AllStaff)]
    public async Task<IActionResult> UploadProof(int id, IFormFile? file, string? note)
    {
        var order = await db.Orders.Include(x => x.Proofs).FirstOrDefaultAsync(x => x.Id == id);
        if (order is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, order)) return Forbid();

        if (!OrderWorkflowService.CanUploadProof(order))
        {
            TempData["Error"] = "A proof can be uploaded only while the job is In Design.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var fileError = await OrderWorkflowService.ValidateProofFileAsync(file);
        if (fileError is not null)
        {
            TempData["Error"] = fileError;
            return RedirectToAction(nameof(Details), new { id });
        }

        db.DesignProofs.Add(new DesignProof
        {
            OrderId = order.Id,
            Version = order.Proofs.Count + 1,
            FileName = await workflow.SaveProofFileAsync(file!),
            DesignerNote = note,
            UploadedBy = User.Identity?.Name
        });
        await db.SaveChangesAsync();
        await workflow.ChangeStageAsync(order, OrderStages.ProofApproval, $"Proof version {order.Proofs.Count} uploaded", User.Identity?.Name ?? "Design & Production");
        await notifications.NotifyAsync(order.CustomerUserId, "Design proof ready", $"Please review the proof for order {order.OrderNumber}.", $"/Customer/Orders/Details/{order.Id}");
        TempData["Success"] = order.CustomerUserId is null
            ? "Proof uploaded. This client has no login, so show them the proof and record their answer here."
            : "Proof uploaded and sent to the customer for approval.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private static readonly Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider ContentTypes = new();

    [HttpGet]
    public async Task<IActionResult> ViewProof(int id)
    {
        var proof = await db.DesignProofs.AsNoTracking().Include(x => x.Order).FirstOrDefaultAsync(x => x.Id == id);
        if (proof?.Order is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, proof.Order)) return Forbid();

        var path = workflow.ProofPath(proof.FileName);
        if (path is null) return NotFound();
        ContentTypes.TryGetContentType(proof.FileName, out var contentType);
        return PhysicalFile(path, contentType ?? "application/octet-stream");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SendMessage(int id, string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return RedirectToAction(nameof(Details), new { id });
        var order = await db.Orders.FindAsync(id);
        if (order is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, order)) return Forbid();

        db.OrderMessages.Add(new OrderMessage { OrderId = id, SenderName = User.Identity?.Name ?? "Staff", FromStaff = true, Body = Shorten(body) });
        await db.SaveChangesAsync();

        await notifications.NotifyAsync(order.CustomerUserId, "Message from our team", $"New note on order {order.OrderNumber}.", $"/Customer/Orders/Details/{order.Id}");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.AllStaff)]
    public async Task<IActionResult> UseMaterial(int id, int materialId, decimal quantity, string? note)
    {
        if (quantity <= 0)
        {
            TempData["Error"] = "Quantity must be greater than zero.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var order = await db.Orders.FindAsync(id);
        var material = await db.Materials.FindAsync(materialId);
        if (order is null || material is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, order)) return Forbid();
        if (!OrderWorkflowService.CanRecordMaterials(order))
        {
            TempData["Error"] = "Materials can be recorded only while the job is In Production or Quality Check.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (quantity > material.QuantityInStock)
        {
            TempData["Error"] = $"Only {material.QuantityInStock:0.##} {material.Unit} of {material.Name} is in stock.";
            return RedirectToAction(nameof(Details), new { id });
        }

        material.QuantityInStock -= quantity;
        db.StockMovements.Add(new StockMovement { MaterialId = materialId, OrderId = id, IsStockIn = false, Quantity = quantity, Note = note is { Length: > 200 } ? note[..200] : note, RecordedBy = User.Identity?.Name });
        await db.SaveChangesAsync();

        if (material.IsLow)
            await notifications.NotifyRoleAsync(AppRoles.Admin, "Low stock", $"{material.Name} is down to {material.QuantityInStock:0.##} {material.Unit}.", "/Admin/Inventory");
        await audit.LogAsync("Used material", nameof(Order), order.OrderNumber, $"{quantity:0.##} {material.Unit} of {material.Name}");
        TempData["Success"] = $"Recorded {quantity:0.##} {material.Unit} of {material.Name}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Design & Production staff see jobs assigned to them or unassigned jobs in progress.
    private IQueryable<Order> VisibleOrders()
    {
        if (User.IsInRole(AppRoles.Admin)) return db.Orders;
        var userId = User.UserId();
        return db.Orders.Where(x => x.DesignerId == userId || x.ProductionStaffId == userId || (x.DesignerId == null && x.ProductionStaffId == null));
    }

    private async Task<bool> HasStaffRole(string? userId)
    {
        if (userId is null) return true;
        var user = await users.FindByIdAsync(userId);
        return user is not null && (await users.IsInRoleAsync(user, AppRoles.DesignAndProduction)
            || await users.IsInRoleAsync(user, AppRoles.Designer)
            || await users.IsInRoleAsync(user, AppRoles.ProductionStaff));
    }

    private async Task<bool> HasRole(string? userId, string role)
    {
        if (userId is null) return true;
        var user = await users.FindByIdAsync(userId);
        return user is not null && (await users.IsInRoleAsync(user, role) || await users.IsInRoleAsync(user, AppRoles.DesignAndProduction));
    }

    private static string Shorten(string text) => text.Length <= 1000 ? text.Trim() : text[..1000];
}
