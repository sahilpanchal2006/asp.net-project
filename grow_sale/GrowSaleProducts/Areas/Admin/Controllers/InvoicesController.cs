using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.Admin)]
public class InvoicesController(ApplicationDbContext db, NotificationService notifications, AuditService audit) : Controller
{
    private static readonly string[] PaymentMethods = ["UPI", "Cash", "Bank Transfer", "Cheque", "Card"];

    public async Task<IActionResult> Index(string? status, string? search)
    {
        var query = db.Invoices.AsNoTracking().Include(x => x.Order).Include(x => x.Payments).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x => x.InvoiceNumber.ToLower().Contains(term) || x.Order!.ClientName.ToLower().Contains(term) || x.Order.OrderNumber.ToLower().Contains(term));
        }

        // Payment status is calculated from the payment rows, so it is filtered after loading.
        var invoices = await query.OrderByDescending(x => x.Id).ToListAsync();
        if (status is "Paid" or "Partly Paid" or "Unpaid") invoices = invoices.Where(x => x.PaymentStatus == status).ToList();
        ViewBag.Status = status;
        ViewBag.Search = search;
        return View(invoices);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(int orderId)
    {
        var order = await db.Orders.Include(x => x.Invoice).FirstOrDefaultAsync(x => x.Id == orderId);
        if (order is null) return NotFound();
        if (order.Invoice is not null) return RedirectToAction(nameof(Details), new { id = order.Invoice.Id });
        if (order.Stage == OrderStages.Cancelled)
        {
            TempData["Error"] = "A cancelled order cannot be invoiced.";
            return RedirectToAction("Details", "Orders", new { id = orderId });
        }

        var invoice = new Invoice
        {
            // A unique placeholder, because the real number uses the database Id.
            InvoiceNumber = Guid.NewGuid().ToString("N"),
            OrderId = order.Id,
            Amount = order.Amount,
            GstPercent = order.GstPercent,
            GstAmount = order.GstAmount,
            Total = order.Total
        };
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        invoice.InvoiceNumber = $"INV-{invoice.IssueDate:yyyy}-{invoice.Id:D4}";
        await db.SaveChangesAsync();

        await audit.LogAsync("Created invoice", nameof(Invoice), invoice.InvoiceNumber, order.OrderNumber);
        await notifications.NotifyAsync(order.CustomerUserId, "Invoice issued", $"Invoice {invoice.InvoiceNumber} was issued for order {order.OrderNumber}.", $"/Customer/Orders/Details/{order.Id}");
        TempData["Success"] = $"Invoice {invoice.InvoiceNumber} created.";
        return RedirectToAction(nameof(Details), new { id = invoice.Id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var invoice = await LoadInvoice(id);
        if (invoice is null) return NotFound();
        ViewBag.PaymentMethods = PaymentMethods;
        return View(invoice);
    }

    public async Task<IActionResult> Print(int id)
    {
        var invoice = await LoadInvoice(id);
        return invoice is null ? NotFound() : View("~/Views/Shared/InvoicePrint.cshtml", invoice);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddPayment(int id, decimal amount, string method, string? reference, DateTime? paidOn)
    {
        var invoice = await db.Invoices.Include(x => x.Payments).Include(x => x.Order).FirstOrDefaultAsync(x => x.Id == id);
        if (invoice is null) return NotFound();

        string? error = null;
        if (amount <= 0) error = "Enter an amount above zero.";
        else if (amount > invoice.Balance) error = $"The payment is more than the balance of ₹{invoice.Balance:N2}.";
        else if (!PaymentMethods.Contains(method)) error = "Choose a valid payment method.";
        else if (paidOn > DateTime.Today) error = "The payment date cannot be in the future.";
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }

        db.Payments.Add(new Payment
        {
            InvoiceId = id,
            Amount = amount,
            Method = method,
            Reference = reference,
            PaidOn = paidOn ?? DateTime.Today,
            RecordedBy = User.Identity?.Name
        });
        await db.SaveChangesAsync();

        await audit.LogAsync("Recorded payment", nameof(Invoice), invoice.InvoiceNumber, $"₹{amount:N2} by {method}");
        await notifications.NotifyAsync(invoice.Order?.CustomerUserId, "Payment received", $"We received ₹{amount:N2} for invoice {invoice.InvoiceNumber}. Thank you.", $"/Customer/Orders/Details/{invoice.OrderId}");
        TempData["Success"] = $"Payment of ₹{amount:N2} recorded.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // Removing money from the books is written to the audit log.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePayment(int id)
    {
        var payment = await db.Payments.Include(x => x.Invoice).FirstOrDefaultAsync(x => x.Id == id);
        if (payment is null) return NotFound();
        db.Payments.Remove(payment);
        await db.SaveChangesAsync();
        await audit.LogAsync("Deleted payment", nameof(Invoice), payment.Invoice?.InvoiceNumber, $"₹{payment.Amount:N2} by {payment.Method}");
        TempData["Success"] = "Payment removed.";
        return RedirectToAction(nameof(Details), new { id = payment.InvoiceId });
    }

    private Task<Invoice?> LoadInvoice(int id) => db.Invoices.AsNoTracking()
        .Include(x => x.Payments)
        .Include(x => x.Order).ThenInclude(x => x!.Quotation).ThenInclude(x => x!.Items)
        .FirstOrDefaultAsync(x => x.Id == id);
}
