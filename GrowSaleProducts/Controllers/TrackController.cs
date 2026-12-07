using GrowSaleProducts.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Controllers;

// Lets a phone or walk-in customer with no login check their job.
public class TrackController(ApplicationDbContext db) : Controller
{
    [HttpGet]
    public IActionResult Index() => View();

    // POST rather than GET, so the phone number never appears in a URL or browser history.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(string? orderNumber, string? phone)
    {
        ViewBag.OrderNumber = orderNumber;
        var digits = LastTenDigits(phone);
        if (string.IsNullOrWhiteSpace(orderNumber) || digits.Length < 10)
        {
            ViewBag.Error = "Enter your order number and the 10-digit phone number on the order.";
            return View();
        }

        var order = await db.Orders.AsNoTracking().Include(x => x.History)
            .FirstOrDefaultAsync(x => x.OrderNumber == orderNumber.Trim().ToUpper());

        // The same message for both failures, so nobody can use this form to discover valid order numbers.
        if (order is null || LastTenDigits(order.ClientPhone) != digits)
        {
            ViewBag.Error = "We could not find an order with those details.";
            return View();
        }
        return View(order);
    }

    private static string LastTenDigits(string? phone)
    {
        var digits = new string((phone ?? "").Where(char.IsDigit).ToArray());
        return digits.Length > 10 ? digits[^10..] : digits;
    }
}
