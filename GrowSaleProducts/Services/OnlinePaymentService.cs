using System.Text.Json;
using GrowSaleProducts.Data;
using GrowSaleProducts.Models;
using Microsoft.EntityFrameworkCore;

namespace GrowSaleProducts.Services;

// Turns a payment confirmed by Razorpay into a normal payment on the invoice.
public class OnlinePaymentService(
    ApplicationDbContext db,
    RazorpayGateway gateway,
    OrderWorkflowService workflow,
    NotificationService notifications,
    AuditService audit,
    ILogger<OnlinePaymentService> logger)
{
    // Razorpay refuses very small amounts, so those are settled at the shop.
    public const decimal MinimumOnlineAmount = 1.01m;

    private bool gatewayFailed;

    public async Task<OnlinePayment?> StartAsync(Invoice invoice, decimal amount)
    {
        var attempt = new OnlinePayment { InvoiceId = invoice.Id, Amount = amount, GatewayOrderId = "" };
        try
        {
            attempt.GatewayOrderId = await gateway.CreateOrderAsync(ToPaise(amount), $"{invoice.InvoiceNumber}-{Guid.NewGuid():N}"[..40]);
        }
        catch (Exception ex) when (IsGatewayFailure(ex))
        {
            logger.LogError(ex, "Could not start an online payment for invoice {InvoiceNumber}.", invoice.InvoiceNumber);
            return null;
        }
        db.OnlinePayments.Add(attempt);
        await db.SaveChangesAsync();
        return attempt;
    }

    // Picks up anything paid but not yet recorded, such as when the customer closed the browser
    // straight after paying. A failure here must never stop the order page from opening.
    public async Task SyncOrderAsync(int orderId)
    {
        if (!gateway.IsConfigured) return;
        var since = DateTime.Now.AddDays(-3);
        var waiting = await db.OnlinePayments.Where(x => x.Invoice!.OrderId == orderId && x.Status == OnlinePaymentStatuses.Created && x.CreatedAt >= since)
            .OrderByDescending(x => x.Id).Take(5).ToListAsync();
        foreach (var attempt in waiting)
        {
            await SyncAsync(attempt);
            // If Razorpay is slow or down, one wait is enough. The next page view tries again.
            if (gatewayFailed) break;
        }
    }

    public async Task<bool> SyncAsync(OnlinePayment attempt)
    {
        if (attempt.Status == OnlinePaymentStatuses.Paid) return true;
        try
        {
            var captured = await gateway.GetCapturedPaymentAsync(attempt.GatewayOrderId);
            return captured is { } payment && await RecordAsync(attempt, payment.PaymentId, payment.Paise);
        }
        catch (Exception ex) when (IsGatewayFailure(ex))
        {
            logger.LogWarning(ex, "Could not check online payment {GatewayOrderId} with Razorpay.", attempt.GatewayOrderId);
            gatewayFailed = true;
            return false;
        }
    }

    private async Task<bool> RecordAsync(OnlinePayment attempt, string paymentId, long paise)
    {
        var invoice = await db.Invoices.Include(x => x.Order).FirstAsync(x => x.Id == attempt.InvoiceId);
        var url = $"/Admin/Invoices/Details/{invoice.Id}";
        if (paise != ToPaise(attempt.Amount))
        {
            logger.LogError("Razorpay reported {Paise} paise for {GatewayOrderId}, expected {Amount}.", paise, attempt.GatewayOrderId, attempt.Amount);
            await notifications.NotifyRoleAsync(AppRoles.Admin, "Check an online payment", $"A payment on invoice {invoice.InvoiceNumber} does not match the amount expected. Please check Razorpay.", url);
            return false;
        }

        attempt.Status = OnlinePaymentStatuses.Paid;
        attempt.GatewayPaymentId = paymentId;
        attempt.PaidAt = DateTime.Now;
        var payment = new Payment { InvoiceId = invoice.Id, OnlinePaymentId = attempt.Id, Amount = attempt.Amount, Method = "Online (Razorpay)", Reference = paymentId, RecordedBy = "Razorpay" };
        db.Payments.Add(payment);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Two requests noticed the same payment at once. The unique index let only one record it.
            db.Entry(payment).State = EntityState.Detached;
            await db.Entry(attempt).ReloadAsync();
            return true;
        }

        var order = invoice.Order!;
        await audit.LogAsync("Received online payment", nameof(Invoice), invoice.InvoiceNumber, $"₹{attempt.Amount:N2}, {paymentId}");
        await notifications.NotifyAsync(order.CustomerUserId, "Payment received", $"We received ₹{attempt.Amount:N2} for order {order.OrderNumber}. Thank you.", $"/Customer/Orders/Details/{order.Id}");
        await notifications.NotifyRoleAsync(AppRoles.Admin, "Online payment received", $"{order.ClientName} paid ₹{attempt.Amount:N2} for order {order.OrderNumber}.", url);

        // Money can arrive after a job was cancelled or paid another way, so a person must look at it.
        var paid = await db.Payments.Where(x => x.InvoiceId == invoice.Id).Select(x => x.Amount).ToListAsync();
        if (order.Stage == OrderStages.Cancelled || paid.Sum() > invoice.Total)
            await notifications.NotifyRoleAsync(AppRoles.Admin, "Refund may be needed", $"Invoice {invoice.InvoiceNumber} has received more than it should. Please check it and refund from Razorpay if needed.", url);

        await workflow.ReleaseIfPaidAsync(order);
        return true;
    }

    private static long ToPaise(decimal amount) => (long)Math.Round(amount * 100);

    private static bool IsGatewayFailure(Exception ex) => ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException;
}
