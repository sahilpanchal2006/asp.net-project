using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Customer.Controllers;

[Area("Customer"), Authorize(Roles = AppRoles.Customer)]
public class OrdersController(ApplicationDbContext db, OrderWorkflowService workflow, NotificationService notifications, OnlinePaymentService payments, RazorpayGateway gateway) : Controller
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    public async Task<IActionResult> Index()
    {
        var userId = User.UserId();
        // Accepted but not yet converted by the admin, so it is not an order yet. Shown so the customer knows it was received.
        ViewBag.BeingConfirmed = await db.Quotations.AsNoTracking().Include(x => x.Items)
            .Where(x => x.CustomerUserId == userId && x.Status == QuoteStatuses.Accepted && x.Order == null).OrderByDescending(x => x.Id).ToListAsync();
        return View(await db.Orders.AsNoTracking().Include(x => x.Invoice).ThenInclude(x => x!.Payments)
            .Where(x => x.CustomerUserId == userId).OrderByDescending(x => x.Id).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var userId = User.UserId();
        if (await db.Orders.AnyAsync(x => x.Id == id && x.CustomerUserId == userId)) await payments.SyncOrderAsync(id);
        var order = await db.Orders.AsNoTracking()
            .Include(x => x.History)
            .Include(x => x.Proofs)
            .Include(x => x.Messages)
            .Include(x => x.Invoice).ThenInclude(x => x!.Payments)
            .Include(x => x.Quotation).ThenInclude(x => x!.Items)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == userId);
        if (order is null) return NotFound();

        ViewBag.HasReview = await db.Testimonials.AnyAsync(x => x.OrderId == id);
        ViewBag.OnlinePaymentsEnabled = gateway.IsConfigured;
        return View(order);
    }

    public async Task<IActionResult> Proof(int id)
    {
        var userId = User.UserId();
        var proof = await db.DesignProofs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Order!.CustomerUserId == userId);
        if (proof is null) return NotFound();

        var path = workflow.ProofPath(proof.FileName);
        if (path is null) return NotFound();
        ContentTypes.TryGetContentType(proof.FileName, out var contentType);
        return PhysicalFile(path, contentType ?? "application/octet-stream");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewProof(int id, bool approve, string? feedback)
    {
        var userId = User.UserId();
        var proof = await db.DesignProofs.Include(x => x.Order).FirstOrDefaultAsync(x => x.Id == id && x.Order!.CustomerUserId == userId);
        if (proof?.Order is null) return NotFound();
        var order = proof.Order;

        if (proof.Status != ProofStatuses.Pending || order.Stage != OrderStages.ProofApproval)
        {
            TempData["Error"] = "This proof has already been reviewed.";
            return RedirectToAction(nameof(Details), new { id = order.Id });
        }
        if (!approve && string.IsNullOrWhiteSpace(feedback))
        {
            TempData["Error"] = "Please tell us what you would like changed.";
            return RedirectToAction(nameof(Details), new { id = order.Id });
        }

        proof.Status = approve ? ProofStatuses.Approved : ProofStatuses.ChangesRequested;
        proof.CustomerFeedback = feedback is { Length: > 1000 } ? feedback[..1000] : feedback;
        proof.ReviewedAt = DateTime.Now;
        await db.SaveChangesAsync();

        var nextStage = approve ? OrderStages.AwaitingPayment : OrderStages.InDesign;
        var note = approve ? $"Customer approved proof version {proof.Version}" : $"Customer requested changes to proof version {proof.Version}";
        await workflow.ChangeStageAsync(order, nextStage, note, User.Identity?.Name ?? "Customer");

        var url = $"/Admin/Orders/Details/{order.Id}";
        var assignedStaffId = order.DesignerId ?? order.ProductionStaffId;
        await notifications.NotifyAsync(assignedStaffId, "Proof reviewed", $"{note} on order {order.OrderNumber}.", url);

        TempData["Success"] = !approve ? "Your changes were sent to our design & production team."
            : order.Stage == OrderStages.AwaitingPayment ? "Thank you. Please make your payment so we can start printing."
            : "Thank you. Your job is moving into production.";
        return RedirectToAction(nameof(Details), new { id = order.Id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SendMessage(int id, string? body)
    {
        var userId = User.UserId();
        var order = await db.Orders.FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == userId);
        if (order is null) return NotFound();

        if (!string.IsNullOrWhiteSpace(body))
        {
            db.OrderMessages.Add(new OrderMessage { OrderId = id, SenderName = order.ClientName, FromStaff = false, Body = body.Length <= 1000 ? body.Trim() : body[..1000] });
            await db.SaveChangesAsync();
            var message = $"{order.ClientName} sent a message about order {order.OrderNumber}.";
            var url = $"/Admin/Orders/Details/{id}";
            await notifications.NotifyRoleAsync(AppRoles.Admin, "Customer message", message, url);
            await notifications.NotifyAsync(order.DesignerId ?? order.ProductionStaffId, "Customer message", message, url);
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Invoice(int id)
    {
        var userId = User.UserId();
        var invoice = await db.Invoices.AsNoTracking()
            .Include(x => x.Payments)
            .Include(x => x.Order).ThenInclude(x => x!.Quotation).ThenInclude(x => x!.Items)
            .FirstOrDefaultAsync(x => x.OrderId == id && x.Order!.CustomerUserId == userId);
        return invoice is null ? NotFound() : View("~/Views/Shared/InvoicePrint.cshtml", invoice);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(int id, int rating, string? message)
    {
        var userId = User.UserId();
        var order = await db.Orders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.CustomerUserId == userId);
        if (order is null) return NotFound();

        if (order.Stage != OrderStages.Delivered || await db.Testimonials.AnyAsync(x => x.OrderId == id))
        {
            TempData["Error"] = "You can leave one review per delivered order.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (rating is < 1 or > 5 || string.IsNullOrWhiteSpace(message) || message.Length > 500)
        {
            TempData["Error"] = "Choose a rating and write a review of up to 500 characters.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // Not published until staff approve it, the same rule as every other testimonial.
        db.Testimonials.Add(new Testimonial { CustomerName = order.ClientName, Message = message.Trim(), Rating = rating, OrderId = id, IsApproved = false });
        await db.SaveChangesAsync();
        await notifications.NotifyRoleAsync(AppRoles.Admin, "New review", $"{order.ClientName} reviewed order {order.OrderNumber}.", "/Admin/Testimonials");
        TempData["Success"] = "Thank you for your review. It will appear on the website after approval.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
