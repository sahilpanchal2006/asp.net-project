using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.AllStaff)]
public class OrdersController(
    ApplicationDbContext db,
    UserManager<IdentityUser> users,
    OrderWorkflowService workflow,
    NotificationService notifications,
    AuditService audit) : Controller
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    public async Task<IActionResult> Index(string? stage, string? search, int page = 1)
    {
        const int pageSize = 15;
        var query = VisibleOrders().AsNoTracking();
        if (OrderStages.All.Contains(stage)) query = query.Where(x => x.Stage == stage);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x => x.OrderNumber.ToLower().Contains(term) || x.ClientName.ToLower().Contains(term) || x.Title.ToLower().Contains(term));
        }

        var total = await query.CountAsync();
        ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Clamp(page, 1, (int)ViewBag.TotalPages);
        ViewBag.Page = page;
        ViewBag.Stage = stage;
        ViewBag.Search = search;
        return View(await query.Include(x => x.Designer).Include(x => x.ProductionStaff)
            .OrderByDescending(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(x => x.Designer)
            .Include(x => x.ProductionStaff)
            .Include(x => x.Quotation)
            .Include(x => x.Invoice).ThenInclude(x => x!.Payments)
            .Include(x => x.History)
            .Include(x => x.Proofs)
            .Include(x => x.Messages)
            .Include(x => x.MaterialsUsed).ThenInclude(x => x.Material)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (order is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, order)) return Forbid();

        ViewBag.AllowedStages = OrderWorkflowService.AllowedStages(User, order);
        if (User.IsInRole(AppRoles.Admin))
        {
            ViewBag.Designers = await users.GetUsersInRoleAsync(AppRoles.Designer);
            ViewBag.ProductionStaff = await users.GetUsersInRoleAsync(AppRoles.ProductionStaff);
        }
        if (User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.ProductionStaff))
            ViewBag.Materials = await db.Materials.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        return View(order);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Assign(int id, string? designerId, string? productionStaffId, DateTime? dueDate, string priority)
    {
        var order = await db.Orders.FindAsync(id);
        if (order is null) return NotFound();

        designerId = string.IsNullOrEmpty(designerId) ? null : designerId;
        productionStaffId = string.IsNullOrEmpty(productionStaffId) ? null : productionStaffId;
        if (!await HasRole(designerId, AppRoles.Designer) || !await HasRole(productionStaffId, AppRoles.ProductionStaff))
            return BadRequest();

        var newDesigner = designerId != order.DesignerId ? designerId : null;
        var newProduction = productionStaffId != order.ProductionStaffId ? productionStaffId : null;
        order.DesignerId = designerId;
        order.ProductionStaffId = productionStaffId;
        order.DueDate = dueDate;
        order.Priority = priority == "Urgent" ? "Urgent" : "Normal";
        await db.SaveChangesAsync();

        var url = $"/Admin/Orders/Details/{order.Id}";
        await notifications.NotifyAsync(newDesigner, "New design job", $"You were assigned order {order.OrderNumber}: {order.Title}.", url);
        await notifications.NotifyAsync(newProduction, "New production job", $"You were assigned order {order.OrderNumber}: {order.Title}.", url);
        await audit.LogAsync("Assigned order", nameof(Order), order.OrderNumber);
        TempData["Success"] = "Assignment saved.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeStage(int id, string stage, string? note)
    {
        var order = await db.Orders.FindAsync(id);
        if (order is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, order)) return Forbid();
        // Checked on the server too: hiding an option in the page is not security.
        if (!OrderWorkflowService.AllowedStages(User, order).Contains(stage)) return Forbid();

        await workflow.ChangeStageAsync(order, stage, note, User.Identity?.Name ?? "Staff");
        TempData["Success"] = $"Order moved to {stage}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin,Designer")]
    public async Task<IActionResult> UploadProof(int id, IFormFile? file, string? note)
    {
        var order = await db.Orders.Include(x => x.Proofs).FirstOrDefaultAsync(x => x.Id == id);
        if (order is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, order)) return Forbid();

        if (order.Stage != OrderStages.Confirmed && order.Stage != OrderStages.InDesign)
        {
            TempData["Error"] = "A proof can be uploaded only while the job is in the design stage.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var fileError = OrderWorkflowService.ValidateProofFile(file);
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
        await workflow.ChangeStageAsync(order, OrderStages.ProofApproval, $"Proof version {order.Proofs.Count} uploaded", User.Identity?.Name ?? "Designer");
        await notifications.NotifyAsync(order.CustomerUserId, "Design proof ready", $"Please review the proof for order {order.OrderNumber}.", $"/Customer/Orders/Details/{order.Id}");
        TempData["Success"] = "Proof uploaded and the job moved to Proof Approval.";
        return RedirectToAction(nameof(Details), new { id });
    }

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
    public async Task<IActionResult> SendMessage(int id, string? body)
    {
        var order = await db.Orders.FindAsync(id);
        if (order is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, order)) return Forbid();

        if (!string.IsNullOrWhiteSpace(body))
        {
            db.OrderMessages.Add(new OrderMessage { OrderId = id, SenderName = User.Identity?.Name ?? "Staff", FromStaff = true, Body = Shorten(body) });
            await db.SaveChangesAsync();
            await notifications.NotifyAsync(order.CustomerUserId, "New message", $"Grow Sale Products replied about order {order.OrderNumber}.", $"/Customer/Orders/Details/{id}");
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin,ProductionStaff")]
    public async Task<IActionResult> UseMaterial(int id, int materialId, decimal quantity, string? note)
    {
        var order = await db.Orders.FindAsync(id);
        if (order is null) return NotFound();
        if (!OrderWorkflowService.CanAccess(User, order)) return Forbid();

        var material = await db.Materials.FindAsync(materialId);
        if (material is null) return NotFound();
        if (quantity <= 0 || quantity > material.QuantityInStock)
        {
            TempData["Error"] = $"Enter a quantity above 0 and no more than the {material.QuantityInStock:0.##} {material.Unit} in stock.";
            return RedirectToAction(nameof(Details), new { id });
        }

        material.QuantityInStock -= quantity;
        db.StockMovements.Add(new StockMovement { MaterialId = materialId, OrderId = id, IsStockIn = false, Quantity = quantity, Note = note, RecordedBy = User.Identity?.Name });
        await db.SaveChangesAsync();

        if (material.IsLow)
            await notifications.NotifyRoleAsync(AppRoles.Admin, "Low stock", $"{material.Name} is down to {material.QuantityInStock:0.##} {material.Unit}.", "/Admin/Inventory");
        await audit.LogAsync("Used material", nameof(Order), order.OrderNumber, $"{quantity:0.##} {material.Unit} of {material.Name}");
        TempData["Success"] = $"Recorded {quantity:0.##} {material.Unit} of {material.Name}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Designers and production staff only ever see the jobs assigned to them.
    private IQueryable<Order> VisibleOrders()
    {
        if (User.IsInRole(AppRoles.Admin)) return db.Orders;
        var userId = User.UserId();
        return User.IsInRole(AppRoles.Designer)
            ? db.Orders.Where(x => x.DesignerId == userId)
            : db.Orders.Where(x => x.ProductionStaffId == userId);
    }

    private async Task<bool> HasRole(string? userId, string role)
    {
        if (userId is null) return true;
        var user = await users.FindByIdAsync(userId);
        return user is not null && await users.IsInRoleAsync(user, role);
    }

    private static string Shorten(string text) => text.Length <= 1000 ? text.Trim() : text[..1000];
}
