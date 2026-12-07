using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.Admin)]
public class ReportsController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index(DateTime? from, DateTime? to)
    {
        var (start, end) = Range(from, to);
        ViewBag.From = start;
        ViewBag.To = end;

        ViewBag.Enquiries = await db.Enquiries.CountAsync(x => x.CreatedAt >= start && x.CreatedAt < end.AddDays(1));
        var quotations = await db.Quotations.AsNoTracking().Include(x => x.Items)
            .Where(x => x.CreatedAt >= start && x.CreatedAt < end.AddDays(1)).ToListAsync();
        ViewBag.Quotes = quotations.Count;
        ViewBag.QuotesAccepted = quotations.Count(x => x.Status == QuoteStatuses.Accepted);
        ViewBag.QuotedValue = quotations.Sum(x => x.GrandTotal);

        var orders = await db.Orders.AsNoTracking().Where(x => x.CreatedAt >= start && x.CreatedAt < end.AddDays(1)).ToListAsync();
        ViewBag.Orders = orders.Count;
        ViewBag.OrdersDelivered = orders.Count(x => x.Stage == OrderStages.Delivered);

        var payments = await db.Payments.AsNoTracking().Where(x => x.PaidOn >= start && x.PaidOn < end.AddDays(1)).ToListAsync();
        ViewBag.Revenue = payments.Sum(x => x.Amount);
        ViewBag.PaymentsByMethod = payments.GroupBy(x => x.Method)
            .Select(group => (Method: group.Key, Amount: group.Sum(x => x.Amount)))
            .OrderByDescending(x => x.Amount).ToList();

        var invoices = await db.Invoices.AsNoTracking().Include(x => x.Payments).ToListAsync();
        ViewBag.Outstanding = invoices.Sum(x => x.Balance);
        ViewBag.Overdue = invoices.Count(x => x.Balance > 0 && x.DueDate < DateTime.Today);

        // Which services bring in the most quoted business over the period.
        var lines = await db.QuotationItems.AsNoTracking().Include(x => x.Quotation).Include(x => x.ServiceItem)
            .Where(x => x.Quotation!.CreatedAt >= start && x.Quotation.CreatedAt < end.AddDays(1)).ToListAsync();
        ViewBag.TopServices = lines.GroupBy(x => x.ServiceItem?.Title ?? "Other / custom")
            .Select(group => (Service: group.Key, Quantity: group.Sum(x => x.Quantity), Value: group.Sum(x => x.LineTotal)))
            .OrderByDescending(x => x.Value).Take(8).ToList();

        return View();
    }

    public async Task<IActionResult> ExportEnquiries(DateTime? from, DateTime? to)
    {
        var (start, end) = Range(from, to);
        var rows = await db.Enquiries.AsNoTracking().Include(x => x.ServiceItem)
            .Where(x => x.CreatedAt >= start && x.CreatedAt < end.AddDays(1))
            .OrderByDescending(x => x.CreatedAt).ToListAsync();
        return Csv("enquiries", ["Id", "Date", "Client", "Company", "Phone", "Email", "Service", "Quantity", "Status"],
            rows.Select(x => new object?[] { x.Id, x.CreatedAt, x.ClientName, x.CompanyName, x.Phone, x.Email, x.ServiceItem?.Title ?? "Custom project", x.Quantity, x.Status }));
    }

    public async Task<IActionResult> ExportOrders(DateTime? from, DateTime? to)
    {
        var (start, end) = Range(from, to);
        var rows = await db.Orders.AsNoTracking().Include(x => x.Invoice).ThenInclude(x => x!.Payments)
            .Where(x => x.CreatedAt >= start && x.CreatedAt < end.AddDays(1))
            .OrderByDescending(x => x.CreatedAt).ToListAsync();
        return Csv("orders", ["Order", "Date", "Client", "Title", "Stage", "Due", "Total", "Invoice", "Paid", "Balance"],
            rows.Select(x => new object?[] { x.OrderNumber, x.CreatedAt, x.ClientName, x.Title, x.Stage, x.DueDate, x.Total, x.Invoice?.InvoiceNumber, x.Invoice?.PaidAmount, x.Invoice?.Balance }));
    }

    public async Task<IActionResult> ExportPayments(DateTime? from, DateTime? to)
    {
        var (start, end) = Range(from, to);
        var rows = await db.Payments.AsNoTracking().Include(x => x.Invoice).ThenInclude(x => x!.Order)
            .Where(x => x.PaidOn >= start && x.PaidOn < end.AddDays(1))
            .OrderByDescending(x => x.PaidOn).ToListAsync();
        return Csv("payments", ["Date", "Invoice", "Client", "Amount", "Method", "Reference", "Recorded by"],
            rows.Select(x => new object?[] { x.PaidOn, x.Invoice?.InvoiceNumber, x.Invoice?.Order?.ClientName, x.Amount, x.Method, x.Reference, x.RecordedBy }));
    }

    private FileContentResult Csv(string name, string[] headers, IEnumerable<object?[]> rows) =>
        File(CsvWriter.Build(headers, rows), "text/csv", $"{name}-{DateTime.Today:yyyy-MM-dd}.csv");

    // Defaults to the last 6 months, and copes with the two dates being entered backwards.
    private static (DateTime Start, DateTime End) Range(DateTime? from, DateTime? to)
    {
        var start = (from ?? DateTime.Today.AddMonths(-6)).Date;
        var end = (to ?? DateTime.Today).Date;
        return start <= end ? (start, end) : (end, start);
    }
}
