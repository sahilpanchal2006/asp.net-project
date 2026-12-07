using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using GrowSaleProducts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Areas.Customer.Controllers;

// The amount is always worked out here from the invoice. Nothing the browser sends can change it.
[Area("Customer"), Authorize(Roles = AppRoles.Customer)]
public class PaymentsController(ApplicationDbContext db, RazorpayGateway gateway, OnlinePaymentService payments, ILogger<PaymentsController> logger) : Controller
{
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(int orderId, bool full)
    {
        await payments.SyncOrderAsync(orderId);
        var userId = User.UserId();
        var order = await db.Orders.AsNoTracking().Include(x => x.Invoice).ThenInclude(x => x!.Payments)
            .FirstOrDefaultAsync(x => x.Id == orderId && x.CustomerUserId == userId);
        if (order is null) return NotFound();

        var invoice = order.Invoice;
        var amount = invoice is null || full ? invoice?.Balance ?? 0 : order.AmountDueNow(invoice);
        if (!gateway.IsConfigured || invoice is null || !order.CanPayOnline || amount < OnlinePaymentService.MinimumOnlineAmount)
        {
            TempData["Error"] = "This order cannot be paid online right now. Please contact us.";
            return RedirectToAction("Details", "Orders", new { id = orderId });
        }

        var attempt = await payments.StartAsync(invoice, amount);
        if (attempt is null)
        {
            TempData["Error"] = "We could not start the payment. You have not been charged. Please try again in a moment.";
            return RedirectToAction("Details", "Orders", new { id = orderId });
        }

        ViewBag.KeyId = gateway.KeyId;
        ViewBag.Attempt = attempt;
        ViewBag.Email = User.Identity?.Name;
        return View(order);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(string? razorpay_order_id, string? razorpay_payment_id, string? razorpay_signature)
    {
        var userId = User.UserId();
        var attempt = await db.OnlinePayments.Include(x => x.Invoice).ThenInclude(x => x!.Order)
            .FirstOrDefaultAsync(x => x.GatewayOrderId == razorpay_order_id && x.Invoice!.Order!.CustomerUserId == userId);
        if (attempt is null) return NotFound();
        var orderId = attempt.Invoice!.OrderId;

        if (string.IsNullOrEmpty(razorpay_payment_id) || string.IsNullOrEmpty(razorpay_signature)
            || !gateway.IsValidSignature(attempt.GatewayOrderId, razorpay_payment_id, razorpay_signature))
        {
            logger.LogWarning("Rejected a payment signature for {GatewayOrderId}.", attempt.GatewayOrderId);
            TempData["Error"] = "We could not verify this payment. If money left your account, please contact us with your order number.";
            return RedirectToAction("Details", "Orders", new { id = orderId });
        }

        TempData["Success"] = await payments.SyncAsync(attempt)
            ? $"Thank you. We received your payment of ₹{attempt.Amount:N2}."
            : "Thank you. We are confirming your payment with the bank, and this page will update shortly.";
        return RedirectToAction("Details", "Orders", new { id = orderId });
    }
}
